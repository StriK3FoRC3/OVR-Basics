// WatchGridEdit: the pure edits of the watch layout (resize, move, swap, wide, palette, new and deleted buttons). No UI; every edit leaves AppSettings.WatchCells valid (Validate changes nothing).
// A cell holds a button Id, "" (empty) or AppSettings.Span (right half of the wide button to its left). The palette is every button that is in no cell.
namespace OvrBasics;

internal static class WatchGridEdit
{
    /// <summary>One item of the grid: its button Id, first cell and width in cells (1 or 2).</summary>
    private readonly record struct Card(string Id, int Cell, int Span);

    private static int Columns(AppSettings s) => Math.Clamp(s.WatchColumns, 0, AppSettings.MaxGrid);
    private static int Rows(AppSettings s) => Math.Clamp(s.WatchRows, 0, AppSettings.MaxGrid);

    /// <summary>The cells padded or cut to columns x rows (a list that is too short or too long is read as if repaired).</summary>
    private static string[] Slots(AppSettings s)
    {
        var slots = new string[Columns(s) * Rows(s)];
        for (int i = 0; i < slots.Length; i++) slots[i] = i < s.WatchCells.Count ? s.WatchCells[i] ?? "" : "";
        return slots;
    }

    private static List<Card> Decode(string[] slots, int columns)
    {
        var cards = new List<Card>();
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].Length > 0 && slots[i] != AppSettings.Span)
                cards.Add(new(slots[i], i, i + 1 < slots.Length && (i + 1) % columns != 0 && slots[i + 1] == AppSettings.Span ? 2 : 1));
        return cards;
    }

    private static void Store(AppSettings s, List<Card> cards, int length)
    {
        var slots = new string[length];
        Array.Fill(slots, "");
        foreach (var card in cards)
        {
            slots[card.Cell] = card.Id;
            if (card.Span == 2) slots[card.Cell + 1] = AppSettings.Span;
        }
        s.WatchCells = [.. slots];
    }

    // ---- Reading ----

    /// <summary>The buttons that are not on the grid, in the order of <see cref="AppSettings.Buttons"/>.</summary>
    public static List<WatchButton> Palette(AppSettings s)
    {
        var placed = new HashSet<string>(s.WatchCells, StringComparer.Ordinal);
        return [.. s.Buttons.Where(b => !placed.Contains(b.Id))];
    }

    /// <summary>The first cell of the button, or -1 when it is in the palette.</summary>
    public static int CellOf(AppSettings s, string id)
    {
        int index = s.WatchCells.IndexOf(id);
        return id.Length == 0 || id == AppSettings.Span ? -1 : index;
    }

    /// <summary>1, or 2 for the left cell of a wide button.</summary>
    public static int SpanAt(AppSettings s, int cell)
    {
        var slots = Slots(s);
        return cell >= 0 && cell < slots.Length && Decode(slots, Columns(s)).FirstOrDefault(c => c.Cell == cell) is { Id: not null } card ? card.Span : 1;
    }

    /// <summary>First empty cell, or -1 when the grid is full.</summary>
    public static int FirstFree(AppSettings s) => Array.FindIndex(Slots(s), cell => cell.Length == 0);

    public static bool IsOnGrid(AppSettings s, string id) => CellOf(s, id) >= 0;

    // ---- Edits (true = something changed) ----

    /// <summary>
    /// A new grid size (0..10 each; 0 columns or rows = no grid, every button goes to the palette): every button keeps its row and column; buttons in cells that no longer exist go back to the palette; a wide button that lost its right cell becomes single.
    /// </summary>
    public static bool Resize(AppSettings s, int columns, int rows)
    {
        columns = Math.Clamp(columns, 0, AppSettings.MaxGrid);
        rows = Math.Clamp(rows, 0, AppSettings.MaxGrid);
        int oldColumns = Columns(s), oldRows = Rows(s);
        if (columns == oldColumns && rows == oldRows) return false;
        var old = Slots(s);
        var result = new string[columns * rows];
        Array.Fill(result, "");
        for (int row = 0; row < Math.Min(oldRows, rows); row++)
            for (int column = 0; column < Math.Min(oldColumns, columns); column++)
                result[row * columns + column] = old[row * oldColumns + column];
        (s.WatchColumns, s.WatchRows, s.WatchCells) = (columns, rows, [.. result]);
        return true;
    }

    /// <summary>
    /// Puts the button on cell <paramref name="to"/> as a single button (from the grid or the palette). A button on that cell swaps with it (it takes the cell this one left) or, when this one came
    /// from the palette, goes to the palette. A wide button that is moved becomes single. Refused (false) for a cell that does not exist or the same single cell.
    /// </summary>
    public static bool Move(AppSettings s, string id, int to) => Drop(s, id, to, false);

    /// <summary>Swaps the buttons of two cells (an empty cell: the button just moves). Either cell may be the right half of a wide button.</summary>
    public static bool Swap(AppSettings s, int cellA, int cellB)
    {
        var slots = Slots(s);
        if (cellA < 0 || cellB < 0 || cellA >= slots.Length || cellB >= slots.Length || cellA == cellB) return false;
        string id = slots[cellA] == AppSettings.Span ? slots[cellA - 1] : slots[cellA];
        return id.Length > 0 && Drop(s, id, cellB, false);
    }

    /// <summary>Makes the button span <paramref name="leftCell"/> and the cell right of it. Refused (false) at the end of a row. A button on the second cell goes to the palette (or takes a free cell the dragged one left).</summary>
    public static bool MakeWide(AppSettings s, string id, int leftCell)
    {
        int columns = Columns(s);
        if (leftCell < 0 || leftCell + 1 >= Columns(s) * Rows(s) || (leftCell + 1) % columns == 0) return false;
        return Drop(s, id, leftCell, true);
    }

    /// <summary>Takes the button off the grid (its wide right half too). False when it was not on the grid.</summary>
    public static bool RemoveToPalette(AppSettings s, string id)
    {
        var slots = Slots(s);
        var cards = Decode(slots, Columns(s));
        int index = cards.FindIndex(c => c.Id == id);
        if (index < 0) return false;
        cards.RemoveAt(index);
        Store(s, cards, slots.Length);
        return true;
    }

    /// <summary>Puts a palette button on the first free cell; returns that cell, or -1 when the grid is full (or the button is unknown or already on the grid).</summary>
    public static int PlaceFirstFree(AppSettings s, string id)
    {
        if (!s.Buttons.Any(b => b.Id == id) || IsOnGrid(s, id)) return -1;
        var slots = Slots(s);
        int cell = Array.FindIndex(slots, c => c.Length == 0);
        if (cell < 0) return -1;
        var cards = Decode(slots, Columns(s));
        cards.Add(new(id, cell, 1));
        Store(s, cards, slots.Length);
        return cell;
    }

    /// <summary>Every button goes to the palette. False when the grid was empty.</summary>
    public static bool Clear(AppSettings s)
    {
        if (s.WatchCells.All(c => string.IsNullOrEmpty(c)) && s.WatchCells.Count == Columns(s) * Rows(s)) return false;
        s.WatchCells = [.. new string[Columns(s) * Rows(s)].Select(_ => "")];
        return true;
    }

    /// <summary>
    /// The drop of the layout editor: the button lands on <paramref name="to"/> (with <paramref name="wide"/> it is the left cell of two and the button spans both); every button under the landing
    /// cells is displaced whole: it takes the cells the dragged button left (a wide one shrinks to one cell when only one is free) or goes back to the palette.
    /// </summary>
    private static bool Drop(AppSettings s, string id, int to, bool wide)
    {
        var slots = Slots(s);
        int columns = Columns(s);
        if (to < 0 || to >= slots.Length || !s.Buttons.Any(b => b.Id == id)) return false;
        var cards = Decode(slots, columns);
        int index = cards.FindIndex(c => c.Id == id);
        Card? origin = index >= 0 ? cards[index] : null;
        if (index >= 0) cards.RemoveAt(index);
        int span = wide && to + 1 < slots.Length && (to + 1) % columns != 0 ? 2 : 1;
        if (wide && span == 1) return false;
        if (origin is { Cell: var cell, Span: var oldSpan } && cell == to && oldSpan == span) return false;
        var displaced = cards.Where(c => c.Cell < to + span && to < c.Cell + c.Span).OrderBy(c => c.Cell).ToList();
        cards.RemoveAll(displaced.Contains);
        cards.Add(new(id, to, span));
        if (origin is { } source)
        {
            var free = Enumerable.Range(source.Cell, source.Span).Where(c => c < to || c >= to + span).ToList();
            foreach (var card in displaced)
            {
                if (free.Count == 0) break;
                int fit = card.Span == 2 && free.Count > 1 && free[1] == free[0] + 1 ? 2 : 1;
                cards.Add(card with { Cell = free[0], Span = fit });
                free.RemoveRange(0, fit);
            }
        }
        Store(s, cards, slots.Length);
        return true;
    }

    // ---- Buttons ----

    /// <summary>The first "Button N" (N = 1, 2, ...) that no button uses as its label.</summary>
    public static string NewLabel(AppSettings s)
    {
        var labels = new HashSet<string>(s.Buttons.Select(b => b.Label), StringComparer.OrdinalIgnoreCase);
        for (int n = 1; ; n++)
            if (!labels.Contains("Button " + n)) return "Button " + n;
    }

    /// <summary>
    /// Adds a Shortcut button with no combo and puts it on the first free cell (if there is one). Null at <see cref="AppSettings.MaxButtons"/> buttons.
    /// <paramref name="cell"/> is the cell it got, -1 = it waits in the palette.
    /// </summary>
    public static WatchButton? NewButton(AppSettings s, out int cell)
    {
        cell = -1;
        if (s.Buttons.Count >= AppSettings.MaxButtons) return null;
        var button = new WatchButton { Label = NewLabel(s), Kind = ButtonKind.KeyCombo };
        while (s.Buttons.Any(b => b.Id == button.Id)) button.Id = AppSettings.NewId();
        s.Buttons.Add(button);
        cell = PlaceFirstFree(s, button.Id);
        return button;
    }

    /// <summary>Removes the button and clears its cells (the span cell of a wide button too). False for an unknown Id.</summary>
    public static bool DeleteButton(AppSettings s, string id)
    {
        int index = s.Buttons.FindIndex(b => b.Id == id);
        if (index < 0) return false;
        RemoveToPalette(s, id);
        s.Buttons.RemoveAt(index);
        return true;
    }
}
