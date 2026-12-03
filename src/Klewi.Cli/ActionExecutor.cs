using System.Diagnostics;

namespace Klewi.Cli;

internal sealed class ActionExecutor
{
    private static readonly IReadOnlyDictionary<string, string> Applications =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["notepad"] = "notepad.exe",
            ["calculator"] = "calc.exe",
            ["explorer"] = "explorer.exe",
            ["paint"] = "mspaint.exe",
            ["task_manager"] = "taskmgr.exe"
        };

    public async Task ExecuteAsync(IEnumerable<AgentAction> actions)
    {
        foreach (var action in actions)
        {
            switch (action.Type.Trim().ToLowerInvariant())
            {
                case "open_app": await OpenApplicationAsync(action.Target); break;
                case "open_url": await OpenWebsiteAsync(action.Target); break;
                default: Console.WriteLine($"Blocked unsupported action type: {action.Type}"); break;
            }
        }
    }

    private static Task OpenApplicationAsync(string target)
    {
        if (!Applications.TryGetValue(target, out var executable))
        {
            Console.WriteLine($"Blocked application: {target}");
            return Task.CompletedTask;
        }

        if (!Confirm($"Allow Klewi to open {target}?"))
            return Task.CompletedTask;

        Process.Start(new ProcessStartInfo { FileName = executable, UseShellExecute = true });
        Console.WriteLine($"Opened {target}.");
        return Task.CompletedTask;
    }

    private static Task OpenWebsiteAsync(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            Console.WriteLine("Blocked invalid or unsupported website URL.");
            return Task.CompletedTask;
        }

        if (!Confirm($"Allow Klewi to open {uri.Host} in your default browser?"))
            return Task.CompletedTask;

        Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        Console.WriteLine($"Opened {uri.Host}.");
        return Task.CompletedTask;
    }

    private static bool Confirm(string prompt)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Write($"{prompt} [y/N] ");
        Console.ResetColor();
        return string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
    }
}
