using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

sealed class SetupForm : Form {
    static readonly Color Ink = Color.FromArgb(26, 42, 61);
    static readonly Color Muted = Color.FromArgb(72, 91, 110);
    static readonly Color Accent = Color.FromArgb(0, 108, 98);
    static readonly string[] Actions = { "toggle", "cancel", "center", "off" };
    readonly TabControl steps = new TabControl { Dock = DockStyle.Fill };
    readonly ComboBox mic = Choice(), stereo = Choice(), call = Choice();
    readonly TextBox name = new TextBox { MaxLength = 30, Dock = DockStyle.Fill };
    readonly ComboBox plus = Choice(), minus = Choice(), center = Choice();
    readonly NumericUpDown low = Step(), high = Step();
    readonly CheckBox suggest = Option("Accept suggestions in an empty draft");
    readonly CheckBox send = Option("Allow sending messages");
    readonly CheckBox clear = Option("Allow clearing the whole draft");
    readonly CheckBox autoStart = Option("Start with Codex");
    readonly CheckBox keep = Option("Keep Bluetooth connected");
    readonly CheckBox recenter = Option("Recenter headset volume");
    readonly CheckBox sync = Option("Sync hands-free volume");
    readonly Button next = Command("Next"), back = Command("Back");
    readonly Button test = Command("Start test"), calibrate = Command("Use measured step");
    readonly Label observed = Note("Press each button once during the test.");
    readonly Label[] seen = { Note("Volume +"), Note("Volume −"), Note("Center") };
    readonly HeadsetProfile saved;
    readonly Label offline = Note("A saved device is offline. Keep the original selections and uncheck Start with Codex to save. Reconnect and refresh before testing.");
    ButtonProbe probe;
    decimal measured;
    bool loading;
    public HeadsetProfile Result { get; private set; }

    public SetupForm(HeadsetProfile initial) {
        saved = initial;
        Text = "Codex Headset Control";
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 248, 250);
        ForeColor = Ink;
        ClientSize = new Size(700, 610);
        MinimumSize = new Size(540, 420);
        Padding = new Padding(18, 12, 18, 12);

        var container = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = Note("Codex Headset Control");
        title.Font = new Font(Font.FontFamily, 16f, FontStyle.Bold);
        title.ForeColor = Ink;
        container.Controls.Add(title, 0, 0);
        container.Controls.Add(Note("For the Windows Codex app with its interface set to Korean."), 0, 1);
        container.Controls.Add(steps, 0, 2);
        Controls.Add(container);
        var device = Page("1  Device");
        Wide(device, Note("Connect one headset. Choose its own audio devices below. Windows defaults stay unchanged."));
        var refresh = Command("Refresh");
        var preset = Command("Use Y3 preset");
        Wide(device, Row(refresh, preset));
        Field(device, "Microphone", mic);
        Field(device, "Stereo output", stereo);
        Field(device, "Hands-free output", call);
        Field(device, "Device name", name);
        Wide(device, Note("Choose None if the headset has no separate hands-free output. Use the Bluetooth name for connection keepalive. Never select your PC speakers for volume controls."));

        Wide(device, offline);

        var buttons = Page("2  Buttons");
        Wide(buttons, Note("Pause other media first. This test reads button signals without recording or editing a draft."));
        Wide(buttons, Row(test, calibrate));
        Wide(buttons, Row(seen));
        Wide(buttons, observed);
        Field(buttons, "Min step (%)", low);
        Field(buttons, "Max step (%)", high);
        Field(buttons, "Volume +", plus);
        Field(buttons, "Volume −", minus);
        Field(buttons, "Center", center);
        Wide(buttons, Note("Clear, Suggest and Send also need permission under Options."));

        var options = Page("3  Options");
        Wide(options, Heading("Draft actions"));
        Wide(options, suggest);
        Wide(options, send);
        Wide(options, clear);
        Wide(options, Note("Windows may report media keys from another device as Center. Volume changes can clear typed text. Enable these actions only after testing."));
        Wide(options, Heading("Startup and connection"));
        Wide(options, autoStart);
        Wide(options, keep);
        Wide(options, recenter);
        Wide(options, sync);
        Wide(options, Note("The last two options adjust headset volume. Leave them off when listening through this headset."));

        var cancel = Command("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        next.FlatStyle = FlatStyle.Flat;
        next.BackColor = Accent;
        next.ForeColor = Color.White;
        next.UseVisualStyleBackColor = false;
        next.FlatAppearance.BorderSize = 0;
        var nav = Row(cancel, back, next);
        nav.Anchor = AnchorStyles.Right;
        container.Controls.Add(nav, 0, 3);
        back.Enabled = false;
        back.Click += delegate { if(steps.SelectedIndex > 0) steps.SelectedIndex--; };
        next.Click += delegate {
            if(steps.SelectedIndex < 2) { steps.SelectedIndex++; return; }
            StopProbe();
            var draft = Draft(true);
            if(draft == null) return;
            Result = draft;
            DialogResult = DialogResult.OK;
        };
        steps.Deselecting += (sender, e) => {
            StopProbe();
            if(e.TabPageIndex == 0 && !ValidDevice()) e.Cancel = true;
        };
        steps.SelectedIndexChanged += delegate {
            back.Enabled = steps.SelectedIndex > 0;
            next.Text = steps.SelectedIndex == 2 ? "Save" : "Next";
        };
        refresh.Click += delegate { Populate(Id(mic), Id(stereo), Id(call)); };
        preset.Click += delegate {
            Populate("Y3 Hands-Free", "Y3", "Y3 Hands-Free");
            name.Text = "Y3";
            low.Value = 5.2m; high.Value = 8.1m;
            if(Id(mic) == "" || Id(stereo) == "" || Id(call) == "")
                Warn("The full Y3 preset was not found. Check the device list and select missing endpoints manually.");
        };
        stereo.SelectedIndexChanged += delegate {
            if(!loading && stereo.SelectedIndex > 0) UseDeviceName();
        };
        foreach(var box in new[]{mic, stereo, call})
            box.SelectedIndexChanged += delegate { if(!loading) SelectionChanged(); };
        call.SelectedIndexChanged += delegate {
            sync.Enabled = call.SelectedIndex > 0;
            if(!loading && !sync.Enabled) sync.Checked = false;
        };
        test.Click += delegate {
            if(probe != null) { StopProbe(); return; }
            var draft = Draft(false);
            if(draft == null) return;
            ResetTest();
            try {
                probe = new ButtonProbe(draft, Observe);
                test.Text = "Stop test";
                observed.Text = "Listening. Try +, − and Center with a pause between taps.";
            } catch(Exception ex) { Warn("Could not start the test. " + ex.Message); }
        };
        calibrate.Click += delegate {
            if(measured <= 0) return;
            low.Value = Math.Max(low.Minimum, measured * .8m);
            high.Value = Math.Min(high.Maximum, measured * 1.2m);
            observed.Text = "Applied the most recent volume step with a 20% tolerance.";
        };
        var profile = initial ?? new HeadsetProfile();
        SetAction(plus, profile.PlusAction);
        SetAction(minus, profile.MinusAction);
        SetAction(center, profile.CenterAction);
        low.Value = Math.Max(low.Minimum, (decimal)profile.MinStep * 100m);
        high.Value = Math.Max(high.Minimum, (decimal)profile.MaxStep * 100m);
        name.Text = profile.Name;
        suggest.Checked = profile.AcceptSuggestion;
        send.Checked = profile.AllowSend;
        clear.Checked = profile.AllowClear;
        autoStart.Checked = profile.AutoStart;
        keep.Checked = profile.KeepAlive;
        recenter.Checked = profile.Recenter;
        Populate(profile.Capture, profile.Stereo, profile.HandsFree);
        sync.Checked = sync.Enabled && profile.SyncCall;
    }

    static Button Command(string text) {
        return new Button { Text = text, AutoSize = true, MinimumSize = new Size(92, 34),
            Padding = new Padding(8, 1, 8, 1), UseVisualStyleBackColor = true };
    }
    static Label Note(string text) {
        return new Label { Text = text, AutoSize = true, ForeColor = Muted,
            Margin = new Padding(4, 5, 4, 7), UseMnemonic = false, Dock = DockStyle.Fill };
    }
    Label Heading(string text) {
        var label = Note(text);
        label.ForeColor = Accent;
        label.Font = new Font(Font, FontStyle.Bold);
        return label;
    }
    static ComboBox Choice() {
        return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    }
    static CheckBox Option(string text) { return new CheckBox { Text = text, AutoSize = true }; }
    static NumericUpDown Step() {
        return new NumericUpDown { DecimalPlaces = 3, Increment = .1m, Minimum = .001m,
            Maximum = 100m, Width = 128 };
    }
    static FlowLayoutPanel Row(params Control[] children) {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        row.Controls.AddRange(children);
        return row;
    }
    TableLayoutPanel Page(string title) {
        var tab = new TabPage(title) { BackColor = Color.White, AutoScroll = true };
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14, 10, 14, 12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tab.Controls.Add(table);
        steps.TabPages.Add(tab);
        return table;
    }
    static void Wide(TableLayoutPanel table, Control item) {
        table.Controls.Add(item, 0, table.RowCount++);
        table.SetColumnSpan(item, 2);
    }
    static void Field(TableLayoutPanel table, string label, Control item) {
        var caption = Note(label);
        caption.ForeColor = Ink;
        item.AccessibleName = label;
        table.Controls.Add(caption, 0, table.RowCount);
        table.Controls.Add(item, 1, table.RowCount++);
    }
    static void SetAction(ComboBox box, string value) {
        box.Items.AddRange(new object[] { "Toggle dictation", "Cancel / Clear", "Suggest / Send", "Off" });
        int index = Array.IndexOf(Actions, value);
        box.SelectedIndex = index >= 0 ? index : 3;
    }

    sealed class Endpoint {
        public string Key, Name, Display;
        public bool Offline;
        public override string ToString() { return Display; }
    }
    static string Id(ComboBox box) {
        var item = box.SelectedItem as Endpoint;
        return item == null ? "" : "{" + item.Key + "}";
    }
    static bool Offline(ComboBox box) {
        var item = box.SelectedItem as Endpoint;
        return item != null && item.Offline;
    }
    static bool Same(string id, string original) {
        return String.Equals(id, original, StringComparison.OrdinalIgnoreCase);
    }
    bool OriginalSelection() {
        return saved != null && Same(Id(mic), saved.Capture) && Same(Id(stereo), saved.Stereo) &&
               Same(Id(call), saved.HandsFree ?? "");
    }
    void SelectionChanged() {
        ResetTest();
        offline.Visible = Offline(mic) || Offline(stereo) || Offline(call);
        if(!OriginalSelection()) send.Checked = clear.Checked = false;
    }
    void Fill(ComboBox box, Dictionary<string,string> devices, string selected, string prompt) {
        box.Items.Clear();
        box.Items.Add(prompt);
        int index = 0;
        string key = String.IsNullOrWhiteSpace(selected) ? null : HeadsetProfile.Match(devices, selected);
        foreach(var item in devices) {
            string label = String.IsNullOrWhiteSpace(item.Value) ? "Unnamed" : item.Value;
            if(label == "Unnamed" || HeadsetProfile.Match(devices, item.Value) == null)
                label += "  ·  " + item.Key.Substring(0, Math.Min(8, item.Key.Length));
            box.Items.Add(new Endpoint { Key = item.Key, Name = item.Value, Display = label });
            if(item.Key == key) index = box.Items.Count - 1;
        }
        if(saved != null && index == 0) {
            string original = box == mic ? saved.Capture : box == stereo ? saved.Stereo : saved.HandsFree;
            Guid id;
            if(Same(original, selected) && Guid.TryParseExact(original, "B", out id)) {
                index = box.Items.Add(new Endpoint {
                    Key = id.ToString("D"), Name = saved.Name, Offline = true,
                    Display = saved.Name + "  ·  Saved device (offline)"
                });
            }
        }
        box.SelectedIndex = index;
    }
    void Populate(string capture, string output, string handsFree) {
        loading = true;
        try {
            var inputs = HeadsetProfile.Devices("Capture");
            var outputs = HeadsetProfile.Devices("Render");
            Fill(mic, inputs, capture, "Choose a microphone");
            Fill(stereo, outputs, output, "Choose an output");
            Fill(call, outputs, handsFree, "None");
        } catch(Exception ex) { Warn("Could not list devices. " + ex.Message); }
        finally {
            loading = false;
            if(!sync.Enabled) sync.Checked = false;
            SelectionChanged();
        }
    }
    void UseDeviceName() {
        string label = ((Endpoint)stereo.SelectedItem).Name ?? "";
        name.Text = label.Substring(0, Math.Min(label.Length, name.MaxLength));
    }
    bool ValidDevice() {
        if(Id(mic) == "" || Id(stereo) == "") return Warn("Choose a microphone and stereo output under Device.");
        if(Id(stereo) == Id(call)) return Warn("Choose different outputs, or select None for hands-free.");
        if(String.IsNullOrWhiteSpace(name.Text)) return Warn("Enter a device name under Device.");
        return true;
    }
    HeadsetProfile Draft(bool saving) {
        if(!ValidDevice()) return null;
        if(low.Value > high.Value) {
            Warn("Min step must not exceed Max step. Check the Buttons tab.");
            return null;
        }
        var result = new HeadsetProfile {
            Name = name.Text.Trim(), Capture = Id(mic), Stereo = Id(stereo), HandsFree = Id(call),
            MinStep = (float)(low.Value / 100m), MaxStep = (float)(high.Value / 100m),
            PlusAction = Actions[plus.SelectedIndex], MinusAction = Actions[minus.SelectedIndex],
            CenterAction = Actions[center.SelectedIndex], AllowSend = send.Checked, AllowClear = clear.Checked,
            AcceptSuggestion = suggest.Checked, AutoStart = autoStart.Checked, KeepAlive = keep.Checked,
            Recenter = recenter.Checked, SyncCall = sync.Enabled && sync.Checked
        };
        try {
            if(result.Resolve()) return result;
            if(Offline(mic) || Offline(stereo) || Offline(call)) {
                if(saving && OriginalSelection() && !result.AutoStart) return result;
                Warn("Reconnect and refresh before changing a saved offline device or testing buttons. To save offline, keep the original devices and turn off Start with Codex.");
            } else Warn("Choose a connected USB or Bluetooth headset for every field. Built-in microphones and PC speakers are unsupported. Reconnect and refresh the device list.");
        } catch(Exception ex) { Warn("Could not verify the selection. " + ex.Message); }
        return null;
    }
    bool Warn(string message) {
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }
    void Observe(string signal, float step) {
        if(probe == null || IsDisposed) return;
        int index = signal == "plus" ? 0 : signal == "minus" ? 1 : signal == "center" ? 2 : -1;
        if(index < 0) return;
        seen[index].Text = new[]{"Volume + detected", "Volume − detected", "Center detected"}[index];
        seen[index].ForeColor = Accent;
        if(index == 2) { observed.Text = "Center signal received."; return; }
        if(step > 0 && step <= 1) {
            measured = Math.Round((decimal)step * 100m, 3);
            calibrate.Enabled = measured >= .001m;
            observed.Text = String.Format("Last volume step {0:0.###}%. Repeat a single tap to check it.", measured);
        }
    }
    void ResetTest() {
        measured = 0;
        calibrate.Enabled = false;
        observed.Text = "Press each button once during the test.";
        seen[0].Text = "Volume +"; seen[1].Text = "Volume −"; seen[2].Text = "Center";
        foreach(var item in seen) item.ForeColor = Muted;
    }
    void StopProbe() {
        if(probe == null) return;
        var current = probe;
        probe = null;
        current.Dispose();
        test.Text = "Start test";
        observed.Text = "Test stopped. No action was sent to Codex.";
    }
    protected override void Dispose(bool disposing) {
        if(disposing) StopProbe();
        base.Dispose(disposing);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        StopProbe();
        base.OnFormClosing(e);
    }
}
