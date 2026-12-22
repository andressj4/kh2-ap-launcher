using System.Media;

namespace FastSeed;

/// <summary>
/// Message box with the launcher's dark theme and buttons in the launcher's language
/// (the Windows one is light and labels its buttons in the Windows language).
/// Same signature as MessageBox.Show; closing with X or Esc counts as Cancel / No.
/// </summary>
static class DarkMsg
{
    static string T(string es, string en) => Engine.T(es, en);

    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None) =>
        Show(null, text, caption, buttons, icon);

    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
    {
        var results = buttons switch
        {
            MessageBoxButtons.OKCancel => new[] { DialogResult.OK, DialogResult.Cancel },
            MessageBoxButtons.YesNo => new[] { DialogResult.Yes, DialogResult.No },
            MessageBoxButtons.YesNoCancel => new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel },
            MessageBoxButtons.RetryCancel => new[] { DialogResult.Retry, DialogResult.Cancel },
            MessageBoxButtons.AbortRetryIgnore => new[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore },
            _ => new[] { DialogResult.OK },
        };
        var dismiss = results.Contains(DialogResult.Cancel) ? DialogResult.Cancel
                    : results.Contains(DialogResult.No) ? DialogResult.No
                    : results[0];

        var (glyph, color, sound) = icon switch
        {
            MessageBoxIcon.Error => ("✖", Theme.Err, SystemSounds.Hand),
            MessageBoxIcon.Warning => ("⚠", Theme.Warn, SystemSounds.Exclamation),
            MessageBoxIcon.Question => ("?", Theme.Gold, SystemSounds.Question),
            MessageBoxIcon.Information => ("i", Theme.Blue, SystemSounds.Asterisk),
            _ => (null, Theme.Text, null),
        };

        using var form = new Form
        {
            Text = caption, BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ShowInTaskbar = owner == null, StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 18, 20, 14),
            KeyPreview = true,
        };
        try { form.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        form.HandleCreated += (_, _) => Theme.DarkTitleBar(form);

        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 2, BackColor = Theme.Bg, Dock = DockStyle.Fill };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        if (glyph != null)
            layout.Controls.Add(new Label
            {
                Text = glyph, AutoSize = true, ForeColor = color, Font = Theme.Make("Segoe UI Semibold", 20f),
                Margin = new Padding(0, 0, 14, 0),
            }, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = text, AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = Theme.Text,
            Margin = new Padding(0, glyph != null ? 6 : 0, 0, 16),
        }, 1, 0);

        var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Bg, Dock = DockStyle.Right, Margin = Padding.Empty };
        FlatBtn first = null;
        foreach (var r in results.Reverse())
        {
            var b = new FlatBtn { Text = Label(r), DialogResult = r, BackColor = Theme.Bg, MinimumSize = new Size(90, 0), Margin = new Padding(8, 0, 0, 0) };
            if (r == results[0]) { b.Primary = true; b.Font = Theme.Bold; first = b; }
            row.Controls.Add(b);
        }
        layout.Controls.Add(row, 0, 1);
        layout.SetColumnSpan(row, 2);
        form.Controls.Add(layout);
        form.AcceptButton = first;
        Theme.Prepare(form);
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { form.DialogResult = dismiss; form.Close(); } };
        form.Shown += (_, _) => { sound?.Play(); first?.Focus(); };

        var result = owner != null ? form.ShowDialog(owner) : form.ShowDialog();
        return results.Contains(result) ? result : dismiss;
    }

    static string Label(DialogResult r) => r switch
    {
        DialogResult.Yes => T("Sí", "Yes"),
        DialogResult.No => "No",
        DialogResult.Cancel => T("Cancelar", "Cancel"),
        DialogResult.Retry => T("Reintentar", "Retry"),
        DialogResult.Abort => T("Abortar", "Abort"),
        DialogResult.Ignore => T("Ignorar", "Ignore"),
        _ => "OK",
    };
}
