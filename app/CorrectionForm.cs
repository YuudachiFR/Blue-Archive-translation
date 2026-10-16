namespace BATraduction;

public class CorrectionForm : Form
{
    readonly TextBox _translation;
    public string Correction => _translation.Text.Trim();

    public CorrectionForm(TranslationEntry e)
    {
        Text = L.T("Corriger une traduction", "Correct a translation");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Normal;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        TextBox Box(string text, bool readOnly) => new()
        {
            Text = text.ReplaceLineEndings("\r\n"),
            Multiline = true,
            ReadOnly = readOnly,
            ScrollBars = ScrollBars.Vertical,
            Size = new Size(460, 70),
            BackColor = readOnly ? Theme.Background : Theme.Card,
            ForeColor = readOnly ? Theme.TextMuted : Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 4, 0, 10),
        };
        _translation = Box(e.Translation, false);

        var column = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(14), WrapContents = false };
        column.Controls.Add(Theme.Label(L.T("Texte d'origine", "Original text"), Theme.Bold, Theme.TextMuted));
        column.Controls.Add(Box(e.Original, true));
        column.Controls.Add(Theme.Label(L.T("Traduction", "Translation"), Theme.Bold));
        column.Controls.Add(_translation);
        column.Controls.Add(Theme.Label(L.T("La correction est enregistrée dans tes corrections et s'applique en quelques secondes.",
                                            "The correction is saved to your corrections and applies within a few seconds."),
                                        Theme.Normal, Theme.TextMuted));

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0) };
        var ok = Theme.Button(L.T("Enregistrer", "Save"), true);
        var cancel = Theme.Button(L.T("Annuler", "Cancel"));
        ok.Click += (_, _) =>
        {
            if (Correction.Length == 0) return;
            DialogResult = DialogResult.OK;
            Close();
        };
        cancel.DialogResult = DialogResult.Cancel;
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        column.Controls.Add(buttons);
        Controls.Add(column);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
