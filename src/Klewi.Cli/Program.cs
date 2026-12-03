using System.Security.Cryptography;
using System.Text;

namespace Klewi.Cli;

internal static class Program
{
    private const string Version = "1.0.0";

    private static async Task<int> Main(string[] args)
    {
        Console.Title = "Klewi CLI";
        PrintBanner();
        var command = args.Length == 0 ? "chat" : args[0].ToLowerInvariant();

        try
        {
            switch (command)
            {
                case "chat": return await RunChatAsync();
                case "config": ConfigureKey(); return 0;
                case "status":
                    Console.WriteLine(File.Exists(KeyPath)
                        ? "Gemini API key: configured (encrypted for this Windows user)"
                        : "Gemini API key: not configured. Run: klewi config");
                    Console.WriteLine($"CLI version: {Version}");
                    return 0;
                case "version":
                case "--version":
                case "-v":
                    Console.WriteLine($"Klewi CLI {Version}");
                    return 0;
                case "help":
                case "--help":
                case "-h":
                    PrintHelp(); return 0;
                default:
                    Console.WriteLine($"Unknown command: {command}");
                    PrintHelp(); return 2;
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("\nCancelled.");
            return 130;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Klewi error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunChatAsync()
    {
        var key = LoadKey();
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("Gemini is not configured. Run klewi config first.");
            return 1;
        }

        using var client = new GeminiClient(key);
        var executor = new ActionExecutor();
        Console.WriteLine("Gemini assistant ready. Type /help or /exit.");

        while (true)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("You > ");
            Console.ResetColor();

            var input = Console.ReadLine();
            if (input is null || input.Equals("/exit", StringComparison.OrdinalIgnoreCase))
                break;
            if (string.IsNullOrWhiteSpace(input))
                continue;
            if (input.Equals("/help", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Examples: open Notepad; open Calculator; open https://example.com");
                continue;
            }

            var plan = await client.CreatePlanAsync(input);
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"Klewi > {plan.Message}");
            Console.ResetColor();

            if (plan.Actions.Count == 0)
                continue;
            if (plan.Actions.Count > 3)
            {
                Console.WriteLine("Safety check: plan contained too many actions and was rejected.");
                continue;
            }

            await executor.ExecuteAsync(plan.Actions);
        }
        return 0;
    }

    private static void ConfigureKey()
    {
        Console.WriteLine("Enter your Gemini API key. Input is hidden.");
        Console.Write("API key > ");
        var key = ReadHiddenInput();
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("No key entered; configuration was not changed.");
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(KeyPath)!);
        var encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(KeyPath, encrypted);
        Console.WriteLine("API key saved encrypted for this Windows user.");
    }

    private static string ReadHiddenInput()
    {
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return value.ToString();
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0) value.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
    }

    private static string? LoadKey()
    {
        if (!File.Exists(KeyPath)) return null;
        var encrypted = File.ReadAllBytes(KeyPath);
        var clear = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(clear);
    }

    private static string KeyPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Klewi", "CLI", "gemini.key");

    private static void PrintBanner()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("""
         _  __ _     _____      _
        | |/ /| |   | ____|    (_)
        | ' / | |   |  _|      | |
        | . \ | |___| |___     | |
        |_|\_\|_____|_____|   _/ |
                            |__/
        """);
        Console.ResetColor();
        Console.WriteLine($"Klewi Desktop • CLI {Version}\n");
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
        Commands:
          klewi             Start the interactive assistant
          klewi chat        Start the interactive assistant
          klewi config      Save your Gemini API key securely
          klewi status      Show configuration status
          klewi version     Show CLI version
          klewi help        Show this help

        Supported desktop actions:
          - Open an allowlisted Windows application
          - Open a valid HTTP/HTTPS website

        Every desktop action requires confirmation.
        Arbitrary shell commands and administrator actions are not supported.
        """);
    }
}
