using System.Windows;

namespace Guf1;

public partial class App : System.Windows.Application
{
    private void App_Startup(object sender, StartupEventArgs e)
    {
        // Individua il runtime BirdNET in background; nella versione portatile, al primo avvio,
        // lo estrae dall'eseguibile mentre l'utente usa già l'app.
        _ = BirdNetRuntime.PrepareAsync();

        var main = new MainWindow();
        main.Show();
    }
}
