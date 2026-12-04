using System.IO;
using System.IO.Compression;

namespace Guf1;

/// <summary>
/// Runtime di analisi BirdNET (Python embeddable minimo + LiteRT + modelli BirdNET V2.4),
/// creato da tools\build-runtime.ps1. Può trovarsi:
///  - nella cartella "runtime" accanto all'eseguibile (versione installata e build di sviluppo);
///  - dentro l'eseguibile come archivio incorporato (versione portatile): al primo avvio viene
///    estratto in %LOCALAPPDATA%\Guf1\runtime\&lt;id build&gt; e riutilizzato agli avvii successivi.
/// </summary>
public sealed class BirdNetRuntime
{
    private const string EmbeddedArchiveName = "Guf1.BirdNetRuntime.zip";
    private const string CompleteMarker = ".estrazione-completata";

    private static readonly object Gate = new();
    private static Task<BirdNetRuntime>? _prepareTask;

    public BirdNetRuntime(string runtimeDir)
    {
        RuntimeDir = runtimeDir;
        PythonExe = Path.Combine(runtimeDir, "python", "python.exe");
        ScriptPath = Path.Combine(runtimeDir, "guf1_birdnet.py");
        ModelPath = Path.Combine(runtimeDir, "models", "BirdNET_GLOBAL_6K_V2.4_Model_FP32.tflite");
    }

    public string RuntimeDir { get; }
    public string PythonExe { get; }
    public string ScriptPath { get; }
    public string ModelPath { get; }

    public bool IsReady =>
        File.Exists(PythonExe) && File.Exists(ScriptPath) && File.Exists(ModelPath);

    /// <summary>
    /// Individua il runtime, estraendolo se necessario. L'operazione viene eseguita una sola volta
    /// per processo; chiamate successive restituiscono lo stesso Task.
    /// </summary>
    public static Task<BirdNetRuntime> PrepareAsync()
    {
        lock (Gate)
        {
            return _prepareTask ??= Task.Run(Locate);
        }
    }

    private static BirdNetRuntime Locate()
    {
        var besideExe = new BirdNetRuntime(Path.Combine(AppContext.BaseDirectory, "runtime"));
        if (besideExe.IsReady)
            return besideExe;

        var assembly = typeof(BirdNetRuntime).Assembly;
        using var archive = assembly.GetManifestResourceStream(EmbeddedArchiveName);
        if (archive is null)
            return besideExe; // nessun runtime: IsReady = false, la UI lo segnala

        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Guf1", "runtime");
        var buildId = assembly.ManifestModule.ModuleVersionId.ToString("N");
        var target = Path.Combine(root, buildId);
        var extracted = new BirdNetRuntime(target);

        if (extracted.IsReady && File.Exists(Path.Combine(target, CompleteMarker)))
            return extracted;

        Directory.CreateDirectory(root);

        // Estrae in una cartella temporanea e la rinomina solo a estrazione completata,
        // così un'interruzione non lascia mai un runtime a metà.
        var temp = Path.Combine(root, $"{buildId}.tmp-{Environment.ProcessId}");
        if (Directory.Exists(temp))
            Directory.Delete(temp, recursive: true);

        ZipFile.ExtractToDirectory(archive, temp);
        File.WriteAllText(Path.Combine(temp, CompleteMarker), DateTime.Now.ToString("O"));

        try
        {
            if (Directory.Exists(target))
                Directory.Delete(target, recursive: true); // estrazione precedente incompleta
            Directory.Move(temp, target);
        }
        catch (IOException) when (File.Exists(Path.Combine(target, CompleteMarker)))
        {
            // Un'altra istanza di GUF1 ha completato l'estrazione nello stesso momento.
            TryDelete(temp);
        }

        RemoveOtherVersions(root, buildId);
        return extracted;
    }

    private static void RemoveOtherVersions(string root, string currentBuildId)
    {
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            if (!string.Equals(Path.GetFileName(dir), currentBuildId, StringComparison.OrdinalIgnoreCase))
                TryDelete(dir);
        }
    }

    private static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* in uso: si riprova al prossimo avvio */ }
    }
}
