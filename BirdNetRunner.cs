using System.Diagnostics;
using System.IO;
using System.Text;

namespace Guf1;

public sealed class BirdNetRunner
{
    private readonly BirdNetRuntime _runtime;

    public BirdNetRunner(BirdNetRuntime runtime)
    {
        _runtime = runtime;
    }

    /// <summary>
    /// Esegue l'analisi BirdNET con le opzioni indicate.
    /// Riporta ogni riga di output; lancia un'eccezione se il processo termina con errore.
    /// </summary>
    public async Task RunAsync(
        BirdNetOptions options,
        IProgress<string> output,
        CancellationToken ct = default)
    {
        if (!_runtime.IsReady)
            throw new InvalidOperationException("Il componente di analisi BirdNET non è presente. Reinstalla GUF1.");

        if (!Directory.Exists(options.InputFolder))
            throw new ArgumentException($"Cartella input non trovata: {options.InputFolder}");

        Directory.CreateDirectory(options.OutputFolder);

        var psi = new ProcessStartInfo
        {
            FileName = _runtime.PythonExe,
            WorkingDirectory = _runtime.RuntimeDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // -I: isolato da variabili d'ambiente e pacchetti Python dell'utente
        // -B: non scrive .pyc nella cartella di installazione
        psi.ArgumentList.Add("-I");
        psi.ArgumentList.Add("-B");
        psi.ArgumentList.Add(_runtime.ScriptPath);

        foreach (var arg in options.ToArguments())
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Impossibile avviare l'analisi BirdNET.");

        // In caso di annullamento termina anche i processi figli (un processo per file analizzato)
        using var killOnCancel = ct.Register(() =>
        {
            try { proc.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* già terminato */ }
        });

        var stdoutTask = ReadStreamAsync(proc.StandardOutput, output);
        var stderrTask = ReadStreamAsync(proc.StandardError, output);

        await proc.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAll(stdoutTask, stderrTask);

        ct.ThrowIfCancellationRequested();

        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"BirdNET terminato con codice {proc.ExitCode}.");
    }

    private static async Task ReadStreamAsync(TextReader reader, IProgress<string> output)
    {
        string? line;
        while ((line = await reader.ReadLineAsync()) is not null)
        {
            if (!string.IsNullOrWhiteSpace(line))
                output.Report(line);
        }
    }
}
