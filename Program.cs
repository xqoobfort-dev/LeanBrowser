// Copyright © 2026 xqoobfort-dev. Licensed under GNU GPLv3.
namespace LeanBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new BrowserForm());
    }
}
