namespace SSCapture.UI;

internal static class SettingsEditorActions
{
    internal const int Height = 44;
    internal const int ButtonWidth = 104;
    internal const int ButtonHeight = 36;
    internal const int ButtonGap = 8;
    // プリセットの一覧は、下に並ぶ「追加」「複製」の2つのボタンと同じ幅にする。
    internal const int PresetListWidth = ButtonWidth * 2 + ButtonGap;
    internal const int PresetListGap = 12;
    internal const string MakeDefaultText = "★既定にする";

    internal static FlowLayoutPanel CreateRow(string name, Button add, Button duplicate, Button save, Button delete)
    {
        var row = new FlowLayoutPanel { Name = name, Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        Button[] buttons = [add, duplicate, save, delete];
        for (int index = 0; index < buttons.Length; index++)
        {
            var button = buttons[index];
            button.AutoSize = false;
            button.Dock = DockStyle.None;
            button.Size = new Size(ButtonWidth, ButtonHeight);
            button.Margin = new Padding(0, 4, index == buttons.Length - 1 ? 0 : ButtonGap, 4);
        }
        row.Controls.AddRange(buttons);
        return row;
    }

    internal static Button CreateButton(string text, string name, Action action, ButtonRole role = ButtonRole.Secondary)
    {
        var button = SettingsForm.MakeButton(text, name, role);
        button.Click += (_, _) => action();
        return button;
    }

    internal static void AddDefaultButton(TableLayoutPanel listColumn, string name, Action action)
    {
        var button = CreateDefaultButton(name, action);
        button.Dock = DockStyle.Fill;
        listColumn.Controls.Add(button, 0, 1);
    }

    internal static Button CreateDefaultButton(string name, Action action)
    {
        var button = CreateButton(MakeDefaultText, name, action);
        button.Margin = new Padding(0, 4, 0, 0);
        return button;
    }
}
