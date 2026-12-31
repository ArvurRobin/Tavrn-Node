namespace Tavrn.TestClient;

/// <summary>Asks the user something in the console.</summary>
internal static class Terminal
{
    /// <summary>Returns the answer, or an empty text if there is no more input.</summary>
    public static string Ask(string question)
    {
        Console.Write($"{question}: ");
        return Console.ReadLine() ?? "";
    }

    /// <summary>The same for a secret, which does not appear on the screen.</summary>
    public static string AskSecretly(string question)
    {
        if (Console.IsInputRedirected)
        {
            return Ask(question);
        }

        Console.Write($"{question}: ");
        string answer = "";
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return answer;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                answer = answer.Length == 0 ? answer : answer[..^1];
            }
            else if (!char.IsControl(key.KeyChar))
            {
                answer += key.KeyChar;
            }
        }
    }
}
