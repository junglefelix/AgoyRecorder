using System.Diagnostics;
using System.Text;

namespace AgoyRecorder.Core.FFmpeg;

/// <summary>Runs a short FFmpeg question and collects everything it prints.</summary>
static class ProcessRunner
{
    public static (int ExitCode, IReadOnlyList<string> Lines) Run(string path, IEnumerable<string> arguments, TimeSpan timeout)
    {
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,      // device names can be in any language
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        var lines = new List<string>();
        void Collect(object sender, DataReceivedEventArgs e)
        {
            if (e.Data != null)
                lock (lines) lines.Add(e.Data);
        }

        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += Collect;
        process.ErrorDataReceived += Collect;
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(true);
            throw new TimeoutException($"{Path.GetFileName(path)} did not answer");
        }
        process.WaitForExit();                              // lets the readers finish
        return (process.ExitCode, lines);
    }
}
