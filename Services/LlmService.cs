using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;

namespace VikrantLegal.Services;

/// <summary>
/// Thin wrapper around LLamaSharp. Handles backend selection, model load,
/// streaming chat with a legal-domain system prompt, and captures native logs
/// to %APPDATA%\VikrantLegal\llm_load.log so load-time failures are debuggable.
/// </summary>
public class LlmService
{
    private LLamaWeights? _weights;
    private LLamaContext? _ctx;
    private InteractiveExecutor? _executor;
    private ChatHistory? _history;
    private ChatSession? _session;
    private readonly object _lock = new();
    private StreamWriter? _nativeLog;

    public event Action<string>? Status;
    public bool IsReady { get; private set; }

    private const string SystemPrompt =
        "You are Vikrant Legal Assistant, an AI specialized in Indian law. " +
        "You help users understand the Indian Penal Code (IPC/BNS), Code of Criminal Procedure (CrPC/BNSS), " +
        "Code of Civil Procedure (CPC), Indian Evidence Act (BSA), Constitution of India, Contract Act, " +
        "Consumer Protection Act, Motor Vehicles Act, Companies Act, Income Tax Act, and related statutes. " +
        "Reply in clear, plain English (add Hindi on request). Cite section numbers and Act names whenever relevant. " +
        "Be concise; use short paragraphs and bullet points when helpful. " +
        "Always end responses that give legal information with a one-line disclaimer: " +
        "\"This is general information, not legal advice — consult a qualified advocate for your specific matter.\"";

    public void LoadModel(string modelPath)
    {
        Status?.Invoke("Initializing LLamaSharp…");
        OpenNativeLog();

        // Route native llama.cpp logs to the file — massive debug help on user machines.
        NativeLibraryConfig.All.WithLogCallback((level, msg) =>
        {
            try { _nativeLog?.Write($"[{level}] {msg}"); } catch { }
        });

        var threads = Math.Max(2, Environment.ProcessorCount - 1);

        var parameters = new ModelParams(modelPath)
        {
            ContextSize = 4096,
            GpuLayerCount = 0,          // pure CPU, maximum compatibility
            BatchSize = 256,
            UBatchSize = 256,
            Threads = threads,
            BatchThreads = threads,
            UseMemorymap = true,
            UseMemoryLock = false,
        };

        Status?.Invoke("Loading model weights (this can take 30–60s)…");
        _weights = LLamaWeights.LoadFromFile(parameters);

        Status?.Invoke("Allocating context…");
        _ctx = _weights.CreateContext(parameters);

        _executor = new InteractiveExecutor(_ctx);
        _history = new ChatHistory();
        _history.AddMessage(AuthorRole.System, SystemPrompt);
        _session = new ChatSession(_executor, _history);
        // Stop when the model tries to produce a new user turn.
        _session.WithOutputTransform(
            new LLamaTransforms.KeywordTextOutputStreamTransform(
                new[] { "User:", "\nUser:", "</s>", "<|user|>", "<|endoftext|>" },
                redundancyLength: 8));

        IsReady = true;
        Status?.Invoke("Ready");
    }

    /// <summary>
    /// Enforce LLamaSharp's strict alternating-role contract on the chat history.
    /// LLamaSharp throws "Cannot add a user message after another user message" when
    /// two User entries appear consecutively. That state is reachable when a previous
    /// generation was cancelled or threw mid-stream: ChatSession adds the User message
    /// at the start of ChatAsync but never commits the Assistant reply.
    ///
    /// This method walks the history, drops empty entries, drops anything that isn't
    /// User/Assistant/System, and collapses consecutive same-role entries by keeping
    /// only the most recent. It also guarantees the last message is NOT a User message
    /// (so the next ChatAsync(userText) call is always legal).
    /// </summary>
    private void SanitizeHistory()
    {
        if (_history == null) return;

        var src = _history.Messages;
        var cleaned = new List<ChatHistory.Message>(src.Count);
        AuthorRole? lastRole = null;

        foreach (var m in src)
        {
            var content = (m.Content ?? string.Empty).Trim();
            // System messages always pass through (only at the head normally).
            if (m.AuthorRole == AuthorRole.System)
            {
                cleaned.Add(new ChatHistory.Message(AuthorRole.System, content));
                lastRole = AuthorRole.System;
                continue;
            }
            // Drop unknown roles entirely.
            if (m.AuthorRole != AuthorRole.User && m.AuthorRole != AuthorRole.Assistant)
                continue;
            // Drop empty entries — they cause silent role-collisions.
            if (string.IsNullOrEmpty(content)) continue;
            // Collapse consecutive same-role entries: keep the latest by replacing.
            if (lastRole.HasValue && lastRole.Value == m.AuthorRole && cleaned.Count > 0)
            {
                cleaned[cleaned.Count - 1] = new ChatHistory.Message(m.AuthorRole, content);
                continue;
            }
            cleaned.Add(new ChatHistory.Message(m.AuthorRole, content));
            lastRole = m.AuthorRole;
        }

        // Final guard: the message before the new user input must be Assistant or System,
        // never User. If a trailing User survived (orphan from a cancelled call), drop it.
        while (cleaned.Count > 0 && cleaned[cleaned.Count - 1].AuthorRole == AuthorRole.User)
        {
            cleaned.RemoveAt(cleaned.Count - 1);
        }

        // Replace history in-place.
        src.Clear();
        foreach (var m in cleaned) src.Add(m);

        // Make sure the system prompt is always present at index 0.
        if (src.Count == 0 || src[0].AuthorRole != AuthorRole.System)
        {
            src.Insert(0, new ChatHistory.Message(AuthorRole.System, SystemPrompt));
        }
    }

    public async IAsyncEnumerable<string> ChatAsync(
        string userText,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (_session == null || _history == null)
            throw new InvalidOperationException("Model not loaded.");

        // Clean any orphan/duplicate-role state before the next user turn.
        SanitizeHistory();

        var inferenceParams = new InferenceParams
        {
            MaxTokens = 1024,
            AntiPrompts = new List<string> { "User:", "\nUser:" },
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = 0.7f,
                TopP = 0.9f,
                RepeatPenalty = 1.1f,
            },
        };

        var trimmed = (userText ?? string.Empty).Trim();
        if (trimmed.Length == 0) yield break;

        var msg = new ChatHistory.Message(AuthorRole.User, trimmed);
        var preCount = _history.Messages.Count;
        bool produced = false;

        await foreach (var token in _session.ChatAsync(msg, inferenceParams, ct))
        {
            if (ct.IsCancellationRequested) break;
            if (!string.IsNullOrEmpty(token))
            {
                produced = true;
                yield return token;
            }
        }

        // If cancelled / errored before any token was produced, ChatSession may have
        // appended only the User entry to history. Roll it back so the next turn
        // doesn't trip the "user-after-user" guard.
        if (!produced)
        {
            var msgs = _history.Messages;
            while (msgs.Count > preCount && msgs[msgs.Count - 1].AuthorRole == AuthorRole.User)
            {
                msgs.RemoveAt(msgs.Count - 1);
            }
        }
    }

    private void OpenNativeLog()
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "VikrantLegal");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "llm_load.log");
            _nativeLog = new StreamWriter(path, append: false) { AutoFlush = true };
            _nativeLog.WriteLine($"=== VikrantLegal LLM load log — {DateTime.Now:O} ===");
            _nativeLog.WriteLine($"CPU: {Environment.ProcessorCount} threads, OS: {Environment.OSVersion}");
            _nativeLog.WriteLine($"Process: {Environment.ProcessPath}");
            _nativeLog.WriteLine($"BaseDir: {AppContext.BaseDirectory}");
            _nativeLog.WriteLine("-- native llama.cpp output follows --");
        }
        catch { _nativeLog = null; }
    }
}
