using SSCapture.Services;
using SSCapture.UI;

namespace SSCapture.Tests;

// 表示倍率150%の設定画面。100%の画面で文字を1.5倍にし、寸法の基準を同じ倍率で下げて150%の配置を再現する。
internal static partial class Program
{
    static void SettingsScaleTests()
    {
        foreach (float scale in new[] { 1F, 1.5F })
            Run($"表示倍率{scale * 100:0}%で設定画面の項目名・ボタン・キー欄が切れずにそろう", () =>
            {
                UiScale.Simulated = scale;
                try
                {
                    using var form = NewSettings();
                    form.TopLevel = false;
                    form.ClientSize = new Size((int)(1200 * scale), (int)(800 * scale));
                    _ = form.Handle;
                    foreach (Control child in Descendants(form)) _ = child.Handle;
                    LayoutTree(form);
                    int Scaled(int value) => (int)Math.Round(value * scale);
                    var tabs = (TabControl)form.Controls.Find("SettingsTabs", true).Single();

                    // 下部のメッセージ欄は3行分で、変更前の96より低い。
                    var status = form.Controls.Find("Status", true).Single();
                    Check(Math.Abs(status.Height + status.Margin.Vertical - (int)Math.Round(SettingsForm.StatusHeight * scale)) <= 2
                        && status.Height >= status.Font.Height * 3, $"下部のメッセージ欄の高さ: {status.Height}");

                    foreach (TabPage page in tabs.TabPages)
                    {
                        tabs.SelectedTab = page;
                        var groups = page.Controls.Find("ShortcutGroups", true).SingleOrDefault() as TabControl;
                        foreach (TabPage view in groups?.TabPages.Cast<TabPage>() ?? [page])
                        {
                            if (groups is not null) groups.SelectedTab = view;
                            LayoutTree(form);
                            CheckTexts(view);
                        }
                    }

                    // 入力・出力プリセットの一覧の下のボタンは同じ高さで、ページを切り替えても同じ位置に並ぶ。
                    // 一覧の幅は「追加」「複製」の2つのボタンの幅にそろえる。
                    var rows = new List<(int DefaultTop, int ActionsTop)>();
                    foreach (var (pageName, listName, defaultName, addName, duplicateName) in new[]
                    {
                        ("入力プリセット", "SavedRegions", "DefaultInputPreset", "AddInputPreset", "DuplicateInputPreset"),
                        ("出力プリセット", "CapturePresetList", "DefaultCapturePreset", "AddCapturePreset", "DuplicateCapturePreset")
                    })
                    {
                        form.SelectCategory(pageName);
                        LayoutTree(form);
                        var page = tabs.SelectedTab!;
                        // 配置の座標を親へたどって足し、ページ内の位置を求める。画面座標への変換は、埋め込みの
                        // 入力プリセットの編集欄（TopLevelでないForm）を通ると、表示していないテスト用の画面では実際の配置と合わないため使わない。
                        Rectangle Bounds(string name)
                        {
                            var control = page.Controls.Find(name, true).Single();
                            var bounds = control.Bounds;
                            for (var parent = control.Parent; parent is not null && parent != page; parent = parent.Parent)
                                bounds.Offset(parent.Location);
                            return bounds;
                        }
                        Rectangle list = Bounds(listName), makeDefault = Bounds(defaultName), add = Bounds(addName), duplicate = Bounds(duplicateName);
                        Equal(add.Height, makeDefault.Height);
                        Equal(Scaled(SettingsEditorActions.ButtonHeight), add.Height);
                        Check(Math.Abs(list.Left - add.Left) <= 1 && Math.Abs(list.Right - duplicate.Right) <= 2,
                            $"{pageName}の一覧の幅が追加・複製と合わない: 一覧={list} 追加={add} 複製={duplicate}");
                        Check(Math.Abs(makeDefault.Width - list.Width) <= 2, $"{pageName}の★既定にするの幅: {makeDefault} 一覧={list}");
                        rows.Add((makeDefault.Top, add.Top));
                    }
                    Check(Math.Abs(rows[0].DefaultTop - rows[1].DefaultTop) <= 1 && Math.Abs(rows[0].ActionsTop - rows[1].ActionsTop) <= 1,
                        $"入力と出力でボタンの位置が違う: {rows[0]} {rows[1]}");

                    // ショートカットキーの欄は修飾キー4つとキーの選択欄がすべて見える。
                    form.ShowPresetShortcuts();
                    LayoutTree(form);
                    foreach (var editor in Descendants(form).OfType<HotkeyEditor>().Where(editor => editor.Visible && editor.Width > 0))
                    {
                        var key = editor.Controls.OfType<ComboBox>().Single();
                        Check(editor.ClientRectangle.Contains(key.Bounds) && key.Width >= Scaled(120),
                            $"{editor.Name} のキー欄が見えない: {key.Bounds} 欄={editor.ClientRectangle}");
                        foreach (var modifier in editor.Controls.OfType<CheckBox>())
                            Check(modifier.Width >= modifier.GetPreferredSize(Size.Empty).Width && modifier.Right <= key.Left,
                                $"{editor.Name} の修飾キー {modifier.Text} が切れる: {modifier.Bounds}");
                    }
                }
                finally { UiScale.Simulated = 1F; }

                void CheckTexts(Control page)
                {
                    foreach (var label in Descendants(page).OfType<Label>().Where(label => label.Visible && label.AutoSize
                        && label.Parent is TableLayoutPanel table && table.GetColumn(label) == 0 && table.GetColumnSpan(label) == 1))
                    {
                        Size preferred = label.GetPreferredSize(Size.Empty);
                        Check(label.Width >= preferred.Width && label.Height >= preferred.Height,
                            $"{page.Text} の項目名「{label.Text}」が切れる: {label.Size} 必要={preferred}");
                    }
                    foreach (var button in Descendants(page).OfType<Button>().Where(button => button.Visible && button.Width > 0 && !button.AutoSize))
                    {
                        Size text = TextRenderer.MeasureText(button.Text, button.Font);
                        Check(text.Width <= button.ClientSize.Width && text.Height <= button.ClientSize.Height,
                            $"{page.Text} のボタン「{button.Text}」の文字が切れる: {button.Size} 文字={text}");
                    }
                }
            });
    }
}
