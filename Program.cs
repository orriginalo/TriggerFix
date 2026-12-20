namespace TriggerFix;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\TriggerFix", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show("TriggerFix уже запущен. Проверьте значок в трее.", "TriggerFix");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
