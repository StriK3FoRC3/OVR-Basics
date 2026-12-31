// Self tests: the editing model of the text fields (TextEdit) and the desktop fields of the panel (keys, mouse, clipboard). The real clipboard is never touched.
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestTextEdit()
    {
        static (string, int, int) State(TextEdit e) => (e.Text, e.Caret, e.Anchor);

        var edit = new TextEdit(@"C:\my games\run.exe");
        CheckEqual(State(edit), (@"C:\my games\run.exe", 19, 19), "Starts with the caret at the end");
        edit.Left(word: true);
        CheckEqual(edit.Caret, 16, "Ctrl+Left: to the start of the extension");
        edit.Left(word: true);
        edit.Left(word: true);
        CheckEqual(edit.Caret, 6, "Ctrl+Left: breaks are skipped");
        edit.Right(word: true);
        CheckEqual(edit.Caret, 12, "Ctrl+Right: to the start of the next word");
        edit.Home();
        edit.Right();
        CheckEqual(State(edit), (edit.Text, 1, 1), "Home, Right");
        edit.End(extend: true);
        CheckEqual((edit.Anchor, edit.Caret, edit.SelectedText), (1, 19, edit.Text[1..]), "Shift+End selects to the end");
        edit.Left();
        CheckEqual(State(edit), (edit.Text, 1, 1), "Left collapses a selection to its start");
        edit.Right(extend: true);
        edit.Right(extend: true);
        edit.Right();
        CheckEqual(State(edit), (edit.Text, 3, 3), "Right collapses a selection to its end");

        edit = new TextEdit("hello world");
        edit.SetCaret(0);
        edit.SetCaret(5, extend: true);
        Check(edit.Insert("Bye"), "Insert over a selection");
        CheckEqual(State(edit), ("Bye world", 3, 3), "...replaces it");
        edit.Insert(",");
        CheckEqual(State(edit), ("Bye, world", 4, 4), "Insert at the caret");
        edit.Backspace();
        edit.Delete();
        CheckEqual(State(edit), ("Byeworld", 3, 3), "Backspace before, Delete after the caret");
        edit = new TextEdit("one two three");
        edit.Backspace(word: true);
        CheckEqual(edit.Text, "one two ", "Ctrl+Backspace takes the word before");
        edit.Home();
        edit.Delete(word: true);
        CheckEqual(edit.Text, "two ", "Ctrl+Delete takes the word after");
        edit.Home();
        Check(!edit.Backspace() && edit.Cut() == "", "Nothing to remove");

        edit = new TextEdit("one two.three");
        edit.SelectWordAt(5);
        CheckEqual(edit.SelectedText, "two", "The word at a character");
        edit.SelectWordAt(7);
        CheckEqual(edit.SelectedText, ".", "A break is its own run");
        edit.SelectWordAt(99);
        CheckEqual(edit.SelectedText, "three", "Past the end: the last word");
        edit.SelectAll();
        Check(edit.AllSelected, "Select all");
        CheckEqual((edit.Cut(), edit.Text), ("one two.three", ""), "Cut returns and removes the selection");

        edit = new TextEdit("ab", 4, c => char.IsAsciiHexDigit(c) ? char.ToUpperInvariant(c) : null);
        Check(edit.Insert("c-zd"), "The filter drops and transforms");
        CheckEqual(edit.Text, "abCD", "...only what is typed");
        Check(!edit.Insert("e") && edit.Text == "abCD", "Over the maximum length is refused");
        edit.SelectAll();
        Check(!edit.Insert("zz") && edit.Text == "abCD", "Nothing left after the filter keeps the selection");
        Check(!edit.Insert("12345") && edit.Insert("1234"), "Too long over a selection is refused whole");

        edit = new TextEdit("a");
        Check(!edit.Undo() && !edit.Redo(), "Nothing to undo at the start");
        edit.Insert("b");
        edit.Insert("c");
        edit.Undo();
        CheckEqual(State(edit), ("ab", 2, 2), "Undo");
        edit.Undo();
        edit.Redo();
        CheckEqual(edit.Text, "ab", "Redo");
        edit.Insert("x");
        Check(!edit.Redo(), "An edit clears redo");
        edit.Revert();
        Check(edit.Text == "ab" && !edit.Redo(), "Revert takes an edit back without redo");
        for (int i = 0; i < TextEdit.MaxUndo + 20; i++) edit.Insert("y");
        int undone = 0;
        while (edit.Undo()) undone++;
        CheckEqual(undone, TextEdit.MaxUndo, "Undo is capped");

        edit = new TextEdit("a\U0001F600b");
        edit.Left();
        edit.Left();
        CheckEqual(edit.Caret, 1, "A surrogate pair is stepped over whole");
        edit.SetCaret(2);
        CheckEqual(edit.Caret, 1, "...and not entered");
        edit.Delete();
        CheckEqual(edit.Text, "ab", "...and deleted whole");

        edit = new TextEdit("ab", 4);
        Check(!edit.Type('\uD83D') && edit.Text == "ab", "The first half of a typed emoji waits");
        Check(edit.Type('\uDE00') && edit.Text == "ab\U0001F600", "...and both halves go in together");
        edit.Undo();
        CheckEqual(State(edit), ("ab", 2, 2), "One undo removes the whole emoji");
        edit.Redo();
        CheckEqual(edit.Text, "ab\U0001F600", "...and one redo brings it back");
        edit = new TextEdit("abc", 4);
        Check(!edit.Type('\uD83D') && !edit.Type('\uDE00') && edit.Text == "abc" && !edit.Undo(), "An emoji over the maximum length is refused whole");
        Check(!edit.Type('\uDE00') && !edit.Insert("\uD83D") && !edit.Type('\uD83D') && edit.Type('d') && edit.Text == "abcd", "Half a pair never goes in");
        CheckEqual(TextEdit.WholePairs("\uDE00a\uD83D\U0001F600b\uD83D"), "a\U0001F600b", "Only whole pairs stay");
    }

    /// <summary>A desktop mouse press (no release).</summary>
    private static void Down(ConfigPanel panel, PointF p, int clicks = 1, bool shift = false) => panel.PointerDown(p, clicks: clicks, shift: shift);

    private static void Tap(ConfigPanel panel, PointF p, int clicks = 1, bool shift = false)
    {
        Down(panel, p, clicks, shift);
        panel.PointerUp(p);
    }

    private static void TestPanelHexField()
    {
        using var panel = Panel();
        var s = panel.SettingsForTest;
        string? copied = null;
        panel.CopyToClipboard = text => { copied = text; return true; };
        OpenAccent(panel);
        Check(!panel.WantsKeys, "No keys wanted before typing");
        Click(panel, "hex:1");
        Check(panel.WantsKeys, "A typed hex chip wants arrows and Tab");
        CheckEqual(panel.TextForTest, ("6000FF", 6, 0), "All selected");

        // Mouse.
        Tap(panel, panel.CaretPointForTest(2));
        CheckEqual(panel.TextForTest, ("6000FF", 2, 2), "A press places the caret");
        Tap(panel, panel.CaretPointForTest(5), shift: true);
        CheckEqual(panel.TextForTest, ("6000FF", 5, 2), "Shift+press extends the selection");
        panel.KeyDown(Keys.Control | Keys.C);
        CheckEqual((copied, panel.MessageForTest), ("00F", "Copied 00F."), "A selected part is copied without #");
        Down(panel, panel.CaretPointForTest(1));
        panel.PointerMove(panel.CaretPointForTest(4));
        CheckEqual(panel.TextForTest, ("6000FF", 4, 1), "A drag selects");
        Check(panel.OverTextField, "I-beam while selecting");
        var left = panel.CaretPointForTest(0);
        panel.PointerMove(new PointF(left.X - 200, left.Y + 100));
        panel.PointerUp(new PointF(left.X - 200, left.Y + 100));
        CheckEqual(panel.TextForTest, ("6000FF", 0, 1), "A drag past the start selects to the start");
        Tap(panel, panel.CaretPointForTest(3), clicks: 2);
        CheckEqual(panel.TextForTest, ("6000FF", 6, 0), "A double-click takes the whole code");
        var chip = Find(panel, "hex:1")!.Bounds;
        panel.PointerMove(new PointF(chip.X + chip.Width / 2f, chip.Y + chip.Height / 2f));
        Check(panel.OverTextField && panel.OverControl, "I-beam over a chip");
        panel.PointerMove(new PointF(600, 650));
        Check(!panel.OverTextField, "No I-beam elsewhere");

        // Keys.
        panel.KeyDown(Keys.Home);
        panel.KeyDown(Keys.Right);
        panel.KeyDown(Keys.Shift | Keys.Right);
        CheckEqual(panel.TextForTest, ("6000FF", 2, 1), "Home, Right, Shift+Right");
        panel.KeyPress('a');
        CheckEqual(panel.TextForTest, ("6A00FF", 2, 2), "A digit replaces the selection, upper-cased");
        panel.KeyPress('1');
        CheckEqual(panel.TextForTest, ("6A00FF", 2, 2), "A seventh digit is ignored");
        panel.KeyDown(Keys.Delete);
        panel.KeyPress('b');
        CheckEqual(panel.TextForTest, ("6AB0FF", 3, 3), "Typed in the middle");
        panel.KeyDown(Keys.Control | Keys.Z);
        panel.KeyDown(Keys.Control | Keys.Z);
        panel.KeyDown(Keys.Control | Keys.Z);
        CheckEqual(panel.TextForTest, ("6000FF", 2, 1), "Ctrl+Z three times");
        panel.KeyDown(Keys.Control | Keys.Y);
        panel.KeyDown(Keys.Control | Keys.Shift | Keys.Z);
        CheckEqual(panel.TextForTest!.Value.Text, "6A0FF", "Ctrl+Y, Ctrl+Shift+Z");

        // Clipboard.
        panel.ClipboardText = () => "#123456";
        panel.KeyDown(Keys.Shift | Keys.Insert);
        CheckEqual(panel.TextForTest, ("123456", 6, 6), "Shift+Insert pastes over the whole code");
        copied = null;
        panel.KeyDown(Keys.Control | Keys.X);
        Check(copied is null && panel.TextForTest!.Value.Text == "123456", "Ctrl+X without a selection does nothing");
        panel.KeyDown(Keys.Control | Keys.Insert);
        CheckEqual(copied, "#123456", "Ctrl+Insert with nothing selected copies the whole code");
        panel.KeyDown(Keys.Shift | Keys.Left);
        panel.KeyDown(Keys.Shift | Keys.Left);
        panel.KeyDown(Keys.Control | Keys.X);
        CheckEqual((copied, panel.TextForTest!.Value.Text), ("56", "1234"), "Ctrl+X cuts the selection");
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Shift | Keys.Delete);
        CheckEqual((copied, panel.TextForTest!.Value.Text), ("#1234", ""), "Shift+Delete cuts all, with #");
        panel.CopyToClipboard = _ => false;
        panel.KeyDown(Keys.Control | Keys.Z);
        panel.KeyDown(Keys.Control | Keys.X);
        CheckEqual((panel.TextForTest!.Value.Text, panel.MessageForTest), ("1234", ConfigPanel.HexCopyFailed), "A failed cut removes nothing");
        Check(!panel.KeyDown(Keys.Control | Keys.Alt | Keys.A), "AltGr is not a shortcut");

        // The caret blinks, and only then redraws.
        for (int i = 0; i < 20; i++) panel.Tick(.25); // let the press bob settle
        panel.KeyDown(Keys.End);
        Check(panel.CaretShownForTest, "Solid after a key");
        panel.Tick(.25);
        Check(!panel.NeedsRedraw, "No redraw within the blink time");
        panel.Tick(.25);
        panel.Tick(.1);
        Check(panel.NeedsRedraw && !panel.CaretShownForTest, "Hidden after 530 ms");
        for (int i = 0; i < 5; i++) panel.Tick(.11);
        Check(panel.CaretShownForTest, "Shown again");

        // Tab.
        panel.KeyDown(Keys.Control | Keys.A);
        foreach (char key in "0A0B0C") panel.KeyPress(key);
        Check(panel.KeyDown(Keys.Tab), "Tab is used");
        CheckEqual((s.AccentColor1, panel.HexForTest.Typing, panel.HexForTest.Marked), (0x0A0B0C, true, true), "Tab applies and goes to the other chip, all selected");
        Check(panel.TextForTest!.Value.Text == HexColor.Format(s.AccentColor2)[1..], "...which shows Color 2");
        panel.KeyDown(Keys.Shift | Keys.Tab);
        CheckEqual(panel.TextForTest!.Value.Text, "0A0B0C", "Shift+Tab goes back");
        panel.KeyDown(Keys.Escape);
        Check(!panel.WantsKeys && panel.TextForTest is null, "Escape ends typing");

        // The VR pointer is unchanged: no desktop edit, no keys wanted.
        panel.TextInputRequested += _ => { };
        ClickVr(panel, "hex:1");
        Check(panel.HexForTest.Typing && panel.TextForTest is null && !panel.WantsKeys && !panel.KeyDown(Keys.Left), "VR typing has no desktop edit");
    }

    private static void TestPanelTextFields()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var button = panel.SettingsForTest.Buttons.First(b => b.Label == "Screenshot");
        Click(panel, "item:" + button.Id);
        string? copied = null;
        panel.CopyToClipboard = text => { copied = text; return true; };

        Click(panel, "field:Name");
        CheckEqual(panel.TextForTest, ("Screenshot", 10, 10), "A click right of the text: caret at the end, nothing selected");
        var at4 = panel.CaretPointForTest(4);
        var at8 = panel.CaretPointForTest(8);
        panel.KeyDown(Keys.Escape);
        Down(panel, at4);
        CheckEqual(panel.TextForTest, ("Screenshot", 4, 4), "A first press puts the caret where it was");
        panel.PointerMove(at8);
        panel.PointerUp(at8);
        CheckEqual(panel.TextForTest, ("Screenshot", 8, 4), "...and a drag selects from there");
        Tap(panel, at4);
        Tap(panel, at8, shift: true);
        CheckEqual(panel.TextForTest, ("Screenshot", 8, 4), "Shift+press extends");
        Tap(panel, at4, clicks: 2);
        CheckEqual(panel.TextForTest, ("Screenshot", 10, 0), "A double-click takes the word");
        Tap(panel, at4);
        panel.KeyPress('-');
        CheckEqual(button.Label, "Scre-enshot", "Typed at the caret, stored live");
        panel.KeyDown(Keys.Control | Keys.Z);
        CheckEqual(button.Label, "Screenshot", "Undo stores live too");
        panel.KeyDown(Keys.Home);
        panel.KeyDown(Keys.Delete);
        CheckEqual(button.Label, "creenshot", "Home, Delete");
        copied = null;
        panel.ShowMessage(null);
        panel.KeyDown(Keys.Control | Keys.C);
        Check(copied is null, "Copy needs a selection");
        panel.KeyDown(Keys.Shift | Keys.End);
        panel.KeyDown(Keys.Control | Keys.C);
        Check(copied == "creenshot" && panel.MessageForTest is null, "Copy, without a message");
        panel.KeyDown(Keys.Control | Keys.X);
        CheckEqual((panel.TextForTest!.Value.Text, button.Label), ("", "creenshot"), "Cut empties the field; an empty name is not stored");
        panel.ClipboardText = () => "Pa\r\nste";
        panel.KeyDown(Keys.Control | Keys.V);
        CheckEqual((button.Label, panel.TextForTest!.Value.Caret), ("Paste", 5), "Paste drops control characters");
        panel.ClipboardText = () => new string('x', WatchButton.MaxLabel);
        panel.KeyDown(Keys.Control | Keys.V);
        Check(button.Label == "Paste" && panel.TextForTest == ("Paste", 5, 5) && panel.MessageForTest is { Length: > 0 }, "A paste over the limit is refused whole");

        // Tab: only the fields the page shows.
        panel.KeyDown(Keys.Tab);
        CheckEqual(panel.TextForTest, ("Paste", 5, 0), "A shortcut button has one field: Tab selects all of it");
        panel.KeyDown(Keys.Escape);
        Click(panel, "segment:Kind:Program");
        Click(panel, "field:Name");
        panel.KeyDown(Keys.Tab);
        foreach (char key in @"C:\" + new string('p', 80) + @"\steam.exe") panel.KeyPress(key);
        Check(button.ProgramPath.EndsWith(@"\steam.exe"), "Tab goes from Name to Program");
        var path = button.ProgramPath;
        var chip = Find(panel, "field:Program or link")!.Field!.Chip;
        var end = panel.CaretPointForTest(path.Length);
        Check(end.X <= chip.Right - 6 && panel.CaretPointForTest(0).X < chip.X, "A long path scrolls so the caret shows");
        Down(panel, new PointF(chip.X + chip.Width / 2f, end.Y));
        int middle = panel.TextForTest!.Value.Caret;
        for (int i = 0; i < 40; i++)
        {
            panel.PointerMove(new PointF(chip.X - 40, end.Y));
            panel.Tick(.1);
        }
        panel.PointerUp(new PointF(chip.X - 40, end.Y));
        CheckEqual(panel.TextForTest, (path, 0, middle), "Holding a drag past the start scrolls to it");
        Check(panel.CaretPointForTest(0).X > chip.X, "...and shows it");
        panel.KeyDown(Keys.Return);

        // A first press on the shortened path lands on the character shown there.
        int tail = path.Length - 4;
        Click(panel, "field:Program or link");
        panel.KeyDown(Keys.End);
        var atTail = panel.CaretPointForTest(tail);
        panel.KeyDown(Keys.Return);
        Down(panel, atTail);
        Check(Math.Abs(panel.TextForTest!.Value.Caret - tail) <= 1, "Caret near the pressed character: " + panel.TextForTest!.Value.Caret);
        panel.PointerMove(atTail + new SizeF(1, 0));
        panel.PointerUp(atTail);
        Check(panel.TextForTest!.Value.Caret == panel.TextForTest!.Value.Anchor, "A tiny move selects nothing");

        panel.KeyDown(Keys.Tab);
        panel.KeyPress('a');
        CheckEqual(button.ProgramArgs, "a", "Tab goes on to Arguments");
        panel.KeyDown(Keys.Tab);
        CheckEqual(panel.TextForTest!.Value.Text, button.Label, "...and wraps to Name");
        panel.KeyDown(Keys.Shift | Keys.Tab);
        CheckEqual(panel.TextForTest, ("a", 1, 0), "Shift+Tab goes back, all selected");
        panel.KeyDown(Keys.Escape);

        // The VR pointer is unchanged.
        TextRequest? request = null;
        panel.TextInputRequested += r => request = r;
        ClickVr(panel, "field:Name");
        Check(request is { Field: "Button name" } && panel.TextForTest is null && !panel.KeyDown(Keys.Left), "VR typing has no desktop edit");
    }

    /// <summary>What is stored always equals what the field shows: hidden characters of a settings file, emoji at the limit, late answers of the SteamVR keyboard. And: measuring once, the caret and the window focus.</summary>
    private static void TestPanelTextFieldSafety()
    {
        WatchButton Program(string path, string args = "") => new() { Id = "t", Label = "Tool", Kind = ButtonKind.Program, ProgramPath = path, ProgramArgs = args };

        // A text too long for 20 px is measured at 20 and 18 px once, not on every redraw.
        using (var panel = Panel(s => s.Buttons.Insert(0, Program(new string('W', WatchButton.MaxPath)))))
        {
            panel.ShowPage(PanelPage.Buttons);
            Click(panel, "item:t");
            Click(panel, "field:Program or link");
            panel.Render();
            int measured = panel.TextMeasuresForTest;
            Check(measured >= 2 && panel.StopsCachedForTest == 2, "Measured at both sizes");
            for (int i = 0; i < 3; i++) { panel.Invalidate(); panel.Render(); }
            panel.KeyDown(Keys.Home);
            panel.Render();
            CheckEqual(panel.TextMeasuresForTest, measured, "A redraw of the same text measures nothing");
            panel.KeyDown(Keys.Back | Keys.Control);
            panel.KeyDown(Keys.Delete);
            panel.Render();
            CheckEqual((panel.TextMeasuresForTest, panel.StopsCachedForTest), (measured + 2, 2), "An edit measures again and replaces the old entries");
            panel.KeyDown(Keys.Return);
            panel.Render();
            CheckEqual(panel.StopsCachedForTest, 0, "Nothing is kept after typing");
        }

        // Control characters from a hand-edited settings file.
        using (var panel = Panel(s => s.Buttons.Insert(0, Program("C:\\no\u0001such\\a.exe", "-a\t-b"))))
        {
            var button = panel.SettingsForTest.Buttons[0];
            panel.ShowPage(PanelPage.Buttons);
            Click(panel, "item:t");
            Click(panel, "field:Program or link");
            CheckEqual((panel.TextForTest!.Value.Text, button.ProgramPath), (@"C:\nosuch\a.exe", @"C:\nosuch\a.exe"), "The field shows the clean path and stores it at once");
            Check(panel.MessageForTest is { Length: > 0 } && panel.IsEditingProgram("t"), "...checked, and the button is busy");
            Check(panel.KeyDown(Keys.Control | Keys.Z) && button.ProgramPath == @"C:\nosuch\a.exe", "Undo does not bring them back");
            panel.KeyDown(Keys.Tab);
            CheckEqual((panel.TextForTest!.Value.Text, button.ProgramArgs), ("-a-b", "-a-b"), "The arguments too");
        }

        // Emoji: one undo, and refused whole at the limit.
        using (var panel = Panel(s => s.Buttons.Insert(0, Program("x", new string('x', WatchButton.MaxArgs - 1)))))
        {
            var button = panel.SettingsForTest.Buttons[0];
            panel.ShowPage(PanelPage.Buttons);
            Click(panel, "item:t");
            Click(panel, "field:Arguments");
            panel.KeyDown(Keys.End); // the click put the caret under the pointer
            foreach (char key in "\U0001F600") panel.KeyPress(key);
            Check(button.ProgramArgs.Length == WatchButton.MaxArgs - 1 && panel.TextForTest!.Value.Text == button.ProgramArgs, "An emoji over the limit is refused whole");
            panel.KeyDown(Keys.Back);
            foreach (char key in "\U0001F600") panel.KeyPress(key);
            Check(button.ProgramArgs.EndsWith("x\U0001F600", StringComparison.Ordinal), "An emoji is typed");
            panel.KeyDown(Keys.Control | Keys.Z);
            CheckEqual(button.ProgramArgs, new string('x', WatchButton.MaxArgs - 2), "One undo removes all of it");
        }

        // The SteamVR keyboard answers after typing went on at the desktop.
        using (var panel = Panel(s => s.Buttons.Insert(0, Program(@"C:\a.exe"))))
        {
            var s = panel.SettingsForTest;
            var button = s.Buttons[0];
            panel.TextInputRequested += _ => { };
            panel.ShowPage(PanelPage.Buttons);
            Click(panel, "item:t");
            ClickVr(panel, "field:Name");
            Click(panel, "field:Program or link");
            panel.SubmitText("Late");
            CheckEqual((button.Label, button.ProgramPath), ("Tool", @"C:\a.exe"), "A late answer is not stored in the field typed at the desktop");
            Check(panel.TextForTest is not null && panel.IsEditingProgram("t"), "...and desktop typing goes on");
            panel.SubmitText(null);
            Check(panel.TextForTest is not null, "A late close does not end it either");
            panel.KeyDown(Keys.Escape);
            ClickVr(panel, "field:Name");
            panel.SubmitText("In time");
            CheckEqual(button.Label, "In time", "An answer in time is stored");

            OpenAccent(panel);
            int color = s.AccentColor1;
            ClickVr(panel, "hex:1");
            Click(panel, "hex:1");
            panel.SubmitText("123456");
            Check(s.AccentColor1 == color && panel.TextForTest is not null, "A late hex answer is dropped too");
        }

        // The caret shows only while the window has the keyboard; typing itself goes on.
        using (var panel = Panel(s => s.Buttons.Insert(0, Program(@"C:\a.exe"))))
        {
            panel.ShowPage(PanelPage.Buttons);
            Click(panel, "item:t");
            Click(panel, "field:Program or link");
            for (int i = 0; i < 20; i++) { panel.Tick(.02); panel.Render(); } // the press bob and the hover fade settle
            panel.KeyDown(Keys.End);
            Check(panel.CaretShownForTest, "Caret with the focus");
            panel.KeyboardFocusLost();
            Check(!panel.CaretShownForTest, "No caret without the focus");
            Check(panel.WantsKeys && panel.TextForTest is not null && panel.IsEditingProgram("t"), "Typing goes on and the button stays busy");
            bool redrawn = false;
            for (int i = 0; i < 20; i++) redrawn |= panel.Tick(.1);
            Check(!redrawn, "No blink redraws without the focus");
            panel.KeyboardFocusGained();
            Check(panel.CaretShownForTest, "Solid again when the focus returns");
            panel.KeyboardFocusLost();
            panel.KeyDown(Keys.Left);
            Check(panel.CaretShownForTest, "A key shows it");
            panel.KeyboardFocusLost();
            Click(panel, "field:Program or link");
            Check(panel.CaretShownForTest, "A click shows it");
        }
    }
}
