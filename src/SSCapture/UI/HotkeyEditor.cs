using SSCapture.Services;

namespace SSCapture.UI;

internal sealed class HotkeyEditor : UserControl
{
    private readonly CheckBox win, ctrl, alt, shift;
    private readonly ComboBox key;
    private bool settingValue;
    private bool initialized, arranging;
    private string notifiedValue = "";
    public event EventHandler? ValueChanged;
    public HotkeyEditor(string name, string value)
    {
        Name = name;
        AutoScaleMode = AutoScaleMode.Dpi;
        Margin = Padding.Empty;
        win = Modifier("Win", Keys.LWin); ctrl = Modifier("Ctrl", Keys.ControlKey); alt = Modifier("Alt", Keys.Menu); shift = Modifier("Shift", Keys.ShiftKey);
        key = new ComboBox { Name = name + "Key", DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left, MinimumSize = new Size(120, 0), Margin = Padding.Empty };
        key.Items.Add(new KeyItem(null, "なし"));
        var seen = new HashSet<int>();
        foreach (Keys code in Enum.GetValues<Keys>())
        {
            try
            {
                var binding = HotkeyBinding.Parse(code.ToString());
                if (binding is { } valid && valid.Modifiers == HotkeyModifiers.None && seen.Add(valid.VirtualKey))
                    key.Items.Add(new KeyItem(valid.VirtualKey, KeyDisplay.Key((Keys)valid.VirtualKey)));
            }
            catch (ArgumentException) { }
        }
        Controls.AddRange([win, ctrl, alt, shift, key]);
        foreach (Control child in Controls)
        {
            child.SizeChanged += (_, _) => ArrangeControls();
            child.FontChanged += (_, _) => ArrangeControls();
            child.HandleCreated += (_, _) => ArrangeControls();
        }
        key.SelectedIndexChanged += (_, _) => NotifyValueChanged();
        foreach (CheckBox modifier in new[] { win, ctrl, alt, shift }) modifier.CheckedChanged += (_, _) => NotifyValueChanged();
        initialized = true;
        ArrangeControls();
        Value = value;
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get
        {
            var modifiers = (win.Checked ? HotkeyModifiers.Windows : 0) | (ctrl.Checked ? HotkeyModifiers.Control : 0) |
                (alt.Checked ? HotkeyModifiers.Alt : 0) | (shift.Checked ? HotkeyModifiers.Shift : 0);
            if (key.SelectedItem is KeyItem { Code: { } code }) return new HotkeyBinding(code, modifiers).ToString();
            return string.Join('+', new[] { win, ctrl, alt, shift }.Where(modifier => modifier.Checked).Select(modifier => modifier.Name));
        }
        set
        {
            string[] parts = value?.Split('+') ?? [];
            bool modifiersOnly = parts.Length > 0 && parts.All(part => part is "Win" or "Ctrl" or "Alt" or "Shift");
            var binding = modifiersOnly ? null : HotkeyBinding.Parse(value);
            int? code = binding?.VirtualKey;
            int index = Enumerable.Range(0, key.Items.Count).FirstOrDefault(i => ((KeyItem)key.Items[i]!).Code == code, -1);
            if (index < 0) throw new ArgumentException("選択できないキーです。");
            settingValue = true;
            try
            {
                win.Checked = IsChecked(win, HotkeyModifiers.Windows);
                ctrl.Checked = IsChecked(ctrl, HotkeyModifiers.Control);
                alt.Checked = IsChecked(alt, HotkeyModifiers.Alt);
                shift.Checked = IsChecked(shift, HotkeyModifiers.Shift);
                key.SelectedIndex = index;
            }
            finally { settingValue = false; }
            NotifyValueChanged();

            bool IsChecked(CheckBox checkbox, HotkeyModifiers modifier) =>
                modifiersOnly ? parts.Contains(checkbox.Name) : binding?.Modifiers.HasFlag(modifier) == true;
        }
    }
    private static CheckBox Modifier(string name, Keys key)
    {
        return new CheckBox { Text = KeyDisplay.Key(key), Name = name, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(0, 0, 10, 0), TextAlign = ContentAlignment.MiddleLeft, CheckAlign = ContentAlignment.MiddleLeft };
    }

    protected override void OnLayout(LayoutEventArgs e)
    { base.OnLayout(e); ArrangeControls(); }

    private void ArrangeControls()
    {
        if (!initialized || arranging) return;
        arranging = true;
        try
        {
            int left = 0;
            foreach (CheckBox modifier in new[] { win, ctrl, alt, shift })
            {
                modifier.Size = modifier.GetPreferredSize(Size.Empty);
                modifier.Location = new Point(left, Math.Max(0, (ClientSize.Height - modifier.Height) / 2));
                left += modifier.Width + modifier.Margin.Right;
            }
            // The native drop-down may change its actual height after font or handle
            // creation. Position only after applying its native preferred height;
            // SizeChanged repeats this calculation when that height changes later.
            key.Size = new Size(Math.Max(key.MinimumSize.Width, ClientSize.Width - left), key.PreferredHeight);
            key.Location = new Point(left, Math.Max(0, (ClientSize.Height - key.Height) / 2));
        }
        finally { arranging = false; }
    }
    private void NotifyValueChanged()
    {
        if (settingValue) return;
        string value = Value;
        if (value == notifiedValue) return;
        notifiedValue = value;
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    private sealed record KeyItem(int? Code, string Label) { public override string ToString() => Label; }
}
