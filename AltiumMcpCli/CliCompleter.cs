namespace AltiumMcpCli;

/// <summary>
/// Console readline loop with live suggestion dropdown and Tab-to-accept completion.
///
/// As the user types, matching tool names or --arguments are shown in a panel
/// below the prompt. Tab accepts the highlighted suggestion. Up/Down navigate the
/// suggestion list when it is open; Up at the top of the list falls through to
/// history navigation. Escape clears the input.
/// </summary>
public sealed class CliCompleter
{
    private readonly List<ToolInfo> _tools;
    private readonly List<string> _history = new();
    private int _historyIndex = -1;
    private int _inputRow;
    private int _promptVisualLen;
    private int _lastSuggestionCount;
    private List<SuggestionLine> _currentSuggestions = [];
    private int _suggestionIndex;
    private int _suggestionScrollOffset;
    private const int MaxSuggestions = 8;

    public static readonly List<string> Builtins =
        ["help", "list", "tasks", "task", "quit", "exit"];

    private record SuggestionLine(string Name, string? Hint, string? TypeHint, bool Required);

    public CliCompleter(List<ToolInfo> tools) => _tools = tools;

    // ─── Public readline ──────────────────────────────────────────────────────

    public string? ReadLine(string prompt)
    {
        EnsureSuggestionSpace(MaxSuggestions);
        Console.Write(prompt);
        _inputRow = Console.CursorTop;
        _promptVisualLen = Console.CursorLeft;
        var buffer = new System.Text.StringBuilder();
        int cursor = 0;
        _historyIndex = _history.Count;
        _lastSuggestionCount = 0;

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    ClearSuggestions();
                    Console.SetCursorPosition(_promptVisualLen + buffer.Length, _inputRow);
                    Console.WriteLine();
                    var line = buffer.ToString();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        _history.Add(line);
                        _historyIndex = _history.Count;
                    }
                    return line;

                case ConsoleKey.Tab:
                    HandleTab(buffer, ref cursor, prompt);
                    DrawSuggestions(prompt, buffer.ToString(), cursor);
                    break;

                case ConsoleKey.Backspace:
                    if (cursor > 0)
                    {
                        buffer.Remove(cursor - 1, 1);
                        cursor--;
                        ResetSuggestionSelection();
                        RedrawLine(prompt, buffer.ToString(), cursor);
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    break;

                case ConsoleKey.Delete:
                    if (cursor < buffer.Length)
                    {
                        buffer.Remove(cursor, 1);
                        ResetSuggestionSelection();
                        RedrawLine(prompt, buffer.ToString(), cursor);
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    break;

                case ConsoleKey.LeftArrow:
                    if (cursor > 0)
                    {
                        cursor--;
                        Console.SetCursorPosition(_promptVisualLen + cursor, _inputRow);
                    }
                    break;

                case ConsoleKey.RightArrow:
                    if (cursor < buffer.Length)
                    {
                        cursor++;
                        Console.SetCursorPosition(_promptVisualLen + cursor, _inputRow);
                    }
                    break;

                case ConsoleKey.Home:
                    cursor = 0;
                    Console.SetCursorPosition(_promptVisualLen, _inputRow);
                    break;

                case ConsoleKey.End:
                    cursor = buffer.Length;
                    Console.SetCursorPosition(_promptVisualLen + cursor, _inputRow);
                    break;

                case ConsoleKey.UpArrow:
                    if (_currentSuggestions.Count > 0 && _suggestionIndex > 0)
                    {
                        // Navigate suggestion list upward
                        _suggestionIndex--;
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    else if (_historyIndex > 0)
                    {
                        // At top of suggestion list (or no suggestions) → history
                        _historyIndex--;
                        var entry = _history[_historyIndex];
                        buffer.Clear();
                        buffer.Append(entry);
                        cursor = buffer.Length;
                        ResetSuggestionSelection();
                        RedrawLine(prompt, buffer.ToString(), cursor);
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    break;

                case ConsoleKey.DownArrow:
                    if (_currentSuggestions.Count > 0 && _suggestionIndex < _currentSuggestions.Count - 1)
                    {
                        // Navigate suggestion list downward
                        _suggestionIndex++;
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    else if (_currentSuggestions.Count == 0)
                    {
                        // No suggestions → history navigation
                        if (_historyIndex < _history.Count - 1)
                        {
                            _historyIndex++;
                            var entry = _history[_historyIndex];
                            buffer.Clear();
                            buffer.Append(entry);
                            cursor = buffer.Length;
                            ResetSuggestionSelection();
                            RedrawLine(prompt, buffer.ToString(), cursor);
                            DrawSuggestions(prompt, buffer.ToString(), cursor);
                        }
                        else if (_historyIndex == _history.Count - 1)
                        {
                            _historyIndex = _history.Count;
                            buffer.Clear();
                            cursor = 0;
                            ResetSuggestionSelection();
                            RedrawLine(prompt, "", 0);
                            DrawSuggestions(prompt, "", 0);
                        }
                    }
                    break;

                case ConsoleKey.Escape:
                    buffer.Clear();
                    cursor = 0;
                    ResetSuggestionSelection();
                    RedrawLine(prompt, "", 0);
                    DrawSuggestions(prompt, "", 0);
                    break;

                default:
                    if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
                    {
                        buffer.Insert(cursor, key.KeyChar);
                        cursor++;
                        ResetSuggestionSelection();
                        RedrawLine(prompt, buffer.ToString(), cursor);
                        DrawSuggestions(prompt, buffer.ToString(), cursor);
                    }
                    break;
            }
        }
    }

    // ─── Tab: accept selected suggestion ─────────────────────────────────────

    private void HandleTab(System.Text.StringBuilder buffer, ref int cursor, string prompt)
    {
        if (_currentSuggestions.Count == 0) return;

        var top = _currentSuggestions[Math.Min(_suggestionIndex, _currentSuggestions.Count - 1)];
        ResetSuggestionSelection();

        string lineAtCursor = buffer.ToString(0, cursor);
        var tokens = Tokenize(lineAtCursor);
        bool firstComplete = lineAtCursor.EndsWith(' ') || tokens.Count > 1;

        if (!firstComplete)
        {
            // Replace first (partial) token with the selected suggestion
            string partial = tokens.Count > 0 ? tokens[0] : "";
            int removeStart = cursor - partial.Length;
            buffer.Remove(removeStart, partial.Length);
            string insertion = top.Name + " ";
            buffer.Insert(removeStart, insertion);
            cursor = removeStart + insertion.Length;
        }
        else
        {
            string lastToken = tokens.Count > 1 ? tokens[^1] : "";
            bool lastIsPartialArg = lastToken.StartsWith("--") && !lineAtCursor.EndsWith(' ');

            if (lastIsPartialArg)
            {
                // Replace the partial "--xxx" token
                int removeStart = cursor - lastToken.Length;
                buffer.Remove(removeStart, lastToken.Length);
                string insertion = top.Name + " ";
                buffer.Insert(removeStart, insertion);
                cursor = removeStart + insertion.Length;
            }
            else
            {
                // Append the suggested arg name at cursor
                string insertion = top.Name + " ";
                buffer.Insert(cursor, insertion);
                cursor += insertion.Length;
            }
        }

        RedrawLine(prompt, buffer.ToString(), cursor);
    }

    // ─── Suggestion computation ───────────────────────────────────────────────

    private List<SuggestionLine> GetSuggestions(string lineUpToCursor)
    {
        if (string.IsNullOrWhiteSpace(lineUpToCursor)) return [];

        var tokens = Tokenize(lineUpToCursor);
        if (tokens.Count == 0) return [];

        string first = tokens[0];
        bool firstComplete = lineUpToCursor.EndsWith(' ') || tokens.Count > 1;

        var matchingTool = _tools.FirstOrDefault(t =>
            string.Equals(t.Name, first, StringComparison.OrdinalIgnoreCase));

        if (matchingTool == null || !firstComplete)
        {
            // Suggest matching tool / builtin names
            string partial = !firstComplete ? first : "";
            if (string.IsNullOrEmpty(partial)) return [];

            var toolsDict = _tools.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
            var allNames = Builtins.Concat(_tools.Select(t => t.Name)).ToList();

            return allNames
                .Where(n => n.StartsWith(partial, StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(n, partial, StringComparison.OrdinalIgnoreCase))
                .Select(n =>
                {
                    string hint = toolsDict.TryGetValue(n, out var ti) ? ti.Description : "builtin";
                    return new SuggestionLine(n, hint, null, false);
                })
                .ToList();
        }

        // Suggest matching --arguments for the matched tool
        string lastToken = tokens.Count > 1 ? tokens[^1] : "";
        bool lastIsPartialArg = lastToken.StartsWith("--") && !lineUpToCursor.EndsWith(' ');

        var usedArgs = tokens.Skip(1)
            .Where(t => t.StartsWith("--"))
            .Select(t => t.TrimStart('-'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Don't count a partially-typed arg as already used
        if (lastIsPartialArg)
            usedArgs.Remove(lastToken.TrimStart('-'));

        string argPartial = lastIsPartialArg ? lastToken.TrimStart('-') : "";

        return matchingTool.Params
            .Where(p => !usedArgs.Contains(p.Name))
            .Where(p => p.Name.StartsWith(argPartial, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(p.Name, argPartial, StringComparison.OrdinalIgnoreCase))
            .Select(p => new SuggestionLine($"--{p.Name}", p.Description, p.Type, p.Required))
            .ToList();
    }

    // ─── Suggestion rendering ──────────────────────────────────────────────────

    private void DrawSuggestions(string prompt, string bufferText, int cursor)
    {
        var suggestions = GetSuggestions(bufferText[..cursor]);
        _currentSuggestions = suggestions;

        // Clamp selection to valid range
        _suggestionIndex = suggestions.Count == 0 ? 0 : Math.Min(_suggestionIndex, suggestions.Count - 1);

        int availableRows = Math.Max(0, Console.WindowTop + Console.WindowHeight - _inputRow - 1);
        int maxDisplay = Math.Min(suggestions.Count, Math.Min(MaxSuggestions, availableRows));

        // When there are more items than fit, reserve one row for the scroll footer
        bool hasMore = suggestions.Count > maxDisplay;
        int visibleItemCount = hasMore && maxDisplay > 0 ? maxDisplay - 1 : maxDisplay;

        // Adjust scroll offset so the selected item is always visible
        if (visibleItemCount > 0)
        {
            if (_suggestionIndex < _suggestionScrollOffset)
                _suggestionScrollOffset = _suggestionIndex;
            if (_suggestionIndex >= _suggestionScrollOffset + visibleItemCount)
                _suggestionScrollOffset = _suggestionIndex - visibleItemCount + 1;
            _suggestionScrollOffset = Math.Clamp(_suggestionScrollOffset, 0, suggestions.Count - visibleItemCount);
        }
        else
        {
            _suggestionScrollOffset = 0;
        }

        int totalDisplayRows = visibleItemCount + (hasMore ? 1 : 0);

        // Clear rows from previous draw that won't be reused
        for (int i = totalDisplayRows; i < _lastSuggestionCount; i++)
        {
            Console.SetCursorPosition(0, _inputRow + 1 + i);
            Console.Write(new string(' ', Console.WindowWidth - 1));
        }

        // Draw visible suggestion items
        for (int i = 0; i < visibleItemCount; i++)
        {
            int idx = _suggestionScrollOffset + i;
            Console.SetCursorPosition(0, _inputRow + 1 + i);
            DrawSuggestionLine(suggestions[idx], isSelected: idx == _suggestionIndex);
        }

        // Draw scroll footer when the list is truncated
        if (hasMore)
        {
            Console.SetCursorPosition(0, _inputRow + 1 + visibleItemCount);
            DrawScrollFooter(_suggestionScrollOffset, visibleItemCount, suggestions.Count);
        }

        _lastSuggestionCount = totalDisplayRows;
        Console.SetCursorPosition(_promptVisualLen + cursor, _inputRow);
    }

    private static void DrawSuggestionLine(SuggestionLine s, bool isSelected)
    {
        int width = Console.WindowWidth - 1;

        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write(isSelected ? "  › " : "    ");

        // Name
        const int NameWidth = 28;
        Console.ForegroundColor = isSelected ? ConsoleColor.Cyan : ConsoleColor.DarkCyan;
        string namePart = s.Name.Length > NameWidth ? s.Name[..NameWidth] : s.Name.PadRight(NameWidth);
        Console.Write(namePart);
        int used = 4 + NameWidth;

        if (s.Required)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.Write(" *");
            used += 2;
        }

        // Type hint
        if (s.TypeHint != null && used + s.TypeHint.Length + 4 < width - 8)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write($"  ({s.TypeHint})");
            used += 4 + s.TypeHint.Length;
        }

        // Description
        if (s.Hint != null)
        {
            int remaining = width - used - 2;
            if (remaining > 6)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                string hint = s.Hint.Length > remaining ? s.Hint[..remaining] + "…" : s.Hint;
                Console.Write($"  {hint}");
            }
        }

        int col = Console.CursorLeft;
        if (col < width)
            Console.Write(new string(' ', width - col));

        Console.ResetColor();
    }

    private static void DrawScrollFooter(int offset, int visibleCount, int total)
    {
        int above = offset;
        int below = total - offset - visibleCount;
        int width = Console.WindowWidth - 1;

        string text = (above > 0, below > 0) switch
        {
            (true,  true)  => $"  ↑ {above} above · ↓ {below} more",
            (true,  false) => $"  ↑ {above} above",
            (false, true)  => $"  ↓ {below} more",
            _              => ""
        };

        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write(text.Length > width ? text[..width] : text.PadRight(width));
        Console.ResetColor();
    }

    private void ClearSuggestions()
    {
        for (int i = 0; i < _lastSuggestionCount; i++)
        {
            Console.SetCursorPosition(0, _inputRow + 1 + i);
            Console.Write(new string(' ', Console.WindowWidth - 1));
        }
        _lastSuggestionCount = 0;
    }

    // ─── Line rendering ───────────────────────────────────────────────────────

    private void RedrawLine(string prompt, string text, int cursor)
    {
        Console.SetCursorPosition(0, _inputRow);
        Console.Write(prompt + text + new string(' ', Math.Max(0, Console.WindowWidth - _promptVisualLen - text.Length - 1)));
        Console.SetCursorPosition(_promptVisualLen + cursor, _inputRow);
    }

    // ─── Parsing helpers ──────────────────────────────────────────────────────

    private void ResetSuggestionSelection()
    {
        _suggestionIndex = 0;
        _suggestionScrollOffset = 0;
    }

    // Scrolls the terminal up if needed so there are at least `lines` blank
    // rows below the cursor for the suggestion dropdown.
    private static void EnsureSuggestionSpace(int lines)
    {
        try
        {
            int available = Console.WindowTop + Console.WindowHeight - Console.CursorTop - 1;
            if (available < lines)
            {
                int needed = lines - available;
                Console.Write(new string('\n', needed));
                Console.SetCursorPosition(0, Console.CursorTop - needed);
            }
        }
        catch (System.IO.IOException) { }
    }

    private static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        foreach (char c in line)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (c == ' ' && !inQuotes)
            {
                if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(c);
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }
}
