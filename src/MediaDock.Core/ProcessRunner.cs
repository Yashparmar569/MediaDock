using System.Diagnostics;
using System.Text;

namespace MediaDock.Core;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string exe, IEnumerable<string> args, Action<string>? onStdoutLine,
        CancellationToken ct, bool captureStdout = true, IDictionary<string, string>? env = null)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        // make bundled ffmpeg/deno discoverable
        psi.Environment["PATH"] = ToolLocator.ToolsDir + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;

        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var so = new StringBuilder(); var se = new StringBuilder();
        var outDone = new TaskCompletionSource(); var errDone = new TaskCompletionSource();
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) { outDone.TrySetResult(); return; }
            if (captureStdout) lock (so) so.AppendLine(e.Data);
            try { onStdoutLine?.Invoke(e.Data); } catch (Exception ex) { Log.Warn("stdout handler: " + ex.Message); }
        };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) { errDone.TrySetResult(); return; }
            lock (se) { se.AppendLine(e.Data); if (se.Length > 200_000) se.Remove(0, 100_000); }
            try { onStdoutLine?.Invoke(e.Data); } catch { }
        };
        if (!p.Start()) throw new MediaDockException(ErrorKind.ToolMissing, "Could not start " + Path.GetFileName(exe));
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { } }))
        {
            await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAny(Task.WhenAll(outDone.Task, errDone.Task), Task.Delay(3000)).ConfigureAwait(false);
        }
        ct.ThrowIfCancellationRequested();
        return new ProcessResult(p.ExitCode, so.ToString(), se.ToString());
    }
}
