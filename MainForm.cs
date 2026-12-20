using System.ComponentModel;
using System.Diagnostics;

namespace TriggerFix;

internal sealed class MainForm : Form
{
    private readonly TriggerPanel left = new("Левый триггер · LT");
    private readonly TriggerPanel right = new("Правый триггер · RT");
    private readonly ComboBox sources = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 152 };
    private readonly Button toggle = new() { Text = "Включить коррекцию", AutoSize = true };
    private readonly Button bus = new() { Text = "Установить ViGEmBus", AutoSize = true };
    private readonly Button hide = new() { Text = "HidHide…", AutoSize = true };
    private readonly Label status = new() { AutoSize = false, Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 12 };
    private readonly NotifyIcon tray;
    private VirtualGamepad? output;
    private Stopwatch? connecting;
    private (TriggerPanel Panel, Calibration Job)? calibration;
    private int sourceSlot = -1;
    private int controllerMask = -1;
    private bool busReady;
    private bool installing;
    private bool restartRequired;

    public MainForm()
    {
        Text = "TriggerFix";
        Icon = SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ClientSize = new(744, 388);
        MinimumSize = new(760, 427);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new(14) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        var firstRow = TriggerPanel.Row(TriggerPanel.Inline("Геймпад"), sources, toggle);
        layout.Controls.Add(firstRow, 0, 0);
        layout.SetColumnSpan(firstRow, 2);
        layout.Controls.Add(left, 0, 1);
        layout.Controls.Add(right, 1, 1);
        var driverRow = TriggerPanel.Row(bus, hide);
        layout.Controls.Add(driverRow, 0, 2);
        layout.SetColumnSpan(driverRow, 2);
        layout.Controls.Add(status, 0, 3);
        layout.SetColumnSpan(status, 2);
        Controls.Add(layout);

        var saved = Settings.Load();
        left.SetRange(saved.Left);
        right.SetRange(saved.Right);
        left.RangeChanged += (_, _) => SaveRanges();
        right.RangeChanged += (_, _) => SaveRanges();
        left.Calibrate.Click += (_, _) => ToggleCalibration(left);
        right.Calibrate.Click += (_, _) => ToggleCalibration(right);
        sources.SelectedIndexChanged += (_, _) => RefreshControls();
        toggle.Click += (_, _) => ToggleOutput();
        bus.Click += async (_, _) => await InstallDriverAsync(DriverSetup.ViGEmBus);
        hide.Click += async (_, _) => await ConfigureHidHideAsync();
        timer.Tick += (_, _) => Poll();
        Shown += (_, _) =>
        {
            RefreshDriver();
            Poll();
            timer.Start();
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть TriggerFix", null, (_, _) => RestoreWindow());
        menu.Items.Add("Выйти", null, (_, _) => Close());
        tray = new NotifyIcon { Icon = Icon, Text = Text, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => RestoreWindow();
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized)
                return;
            tray.Visible = true;
            Hide();
        };
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        tray.Visible = false;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (installing && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }
        timer.Stop();
        StopOutput();
        timer.Dispose();
        var menu = tray.ContextMenuStrip;
        tray.Dispose();
        menu?.Dispose();
        base.OnFormClosing(e);
    }

    private void Poll()
    {
        if (output == null)
            DetectSources();

        int slot = output == null ? sources.SelectedItem is Source selected ? selected.Slot : -1 : sourceSlot;
        if (slot < 0 || !XInput.Read(slot, out var raw))
        {
            if (output != null || calibration != null)
            {
                StopOutput();
                CancelCalibration();
                status.Text = "Геймпад отключён. Подключите его и снова включите коррекцию.";
            }
            left.ShowValues(0);
            right.ShowValues(0);
            return;
        }

        left.ShowValues(raw.LeftTrigger);
        right.ShowValues(raw.RightTrigger);
        if (calibration is { } active)
        {
            var measurement = active.Job.Read(active.Panel == left ? raw.LeftTrigger : raw.RightTrigger);
            if (measurement == null)
            {
                if (active.Panel.Prompt.Text != active.Job.Prompt)
                    active.Panel.Prompt.Text = active.Job.Prompt;
            }
            else
            {
                active.Panel.SetRange(measurement);
                CancelCalibration();
                active.Panel.Prompt.Text = $"Сохранён диапазон {measurement.Min}–{measurement.Max}%";
                SaveRanges();
            }
        }

        if (output == null)
            return;
        try
        {
            if (connecting != null)
            {
                if (!output.TryGetSlot(out int virtualSlot) || !XInput.Read(virtualSlot, out _))
                {
                    if (connecting.Elapsed >= TimeSpan.FromSeconds(4))
                    {
                        StopOutput();
                        status.Text = "Windows не назначила слот виртуальному Xbox. Освободите один слот XInput и попробуйте снова.";
                    }
                    return;
                }

                if (virtualSlot == sourceSlot)
                {
                    StopOutput();
                    status.Text = "Исходный геймпад сменил слот. Подключите его и снова включите коррекцию.";
                    return;
                }

                connecting = null;
                status.Text = "Коррекция включена. Можно запускать игру.";
                RefreshControls();
            }
            output.Copy(raw, left.Range.Apply(raw.LeftTrigger), right.Range.Apply(raw.RightTrigger), slot);
        }
        catch (Exception ex)
        {
            StopOutput();
            status.Text = $"Коррекция остановлена. {ex.Message}";
        }
    }

    private void DetectSources()
    {
        int mask = 0;
        for (int slot = 0; slot < 4; slot++)
        {
            if (XInput.Read(slot, out _))
                mask |= 1 << slot;
        }
        if (mask == controllerMask)
            return;

        controllerMask = mask;
        int previous = sources.SelectedItem is Source selected ? selected.Slot : -1;
        CancelCalibration();
        sources.BeginUpdate();
        sources.Items.Clear();
        for (int slot = 0; slot < 4; slot++)
        {
            if ((mask & (1 << slot)) != 0)
                sources.Items.Add(new Source(slot));
        }
        int oldSelection = sources.Items.IndexOf(new Source(previous));
        if (sources.Items.Count > 0)
            sources.SelectedIndex = oldSelection >= 0 ? oldSelection : 0;
        sources.EndUpdate();
        RefreshControls();
        if (mask == 0 && busReady && !installing && !restartRequired)
            status.Text = "Подключите 8BitDo в режиме XInput.";
    }

    private void ToggleOutput()
    {
        if (output != null)
        {
            StopOutput();
            status.Text = "Коррекция выключена.";
            return;
        }
        if (sources.SelectedItem is not Source selected || !XInput.Read(selected.Slot, out _))
            return;

        sourceSlot = selected.Slot;
        try
        {
            output = new VirtualGamepad();
            connecting = Stopwatch.StartNew();
            status.Text = "Подключение виртуального геймпада…";
        }
        catch (Exception ex)
        {
            StopOutput();
            status.Text = $"Не удалось создать виртуальный геймпад. {ex.Message}";
        }
        RefreshControls();
    }

    private void StopOutput()
    {
        var previous = output;
        output = null;
        if (previous != null)
        {
            if (connecting == null)
                XInput.Rumble(sourceSlot, 0, 0);
            try { previous.Dispose(); }
            catch (Exception ex) { Debug.WriteLine(ex); }
            controllerMask = -1;
        }
        connecting = null;
        sourceSlot = -1;
        RefreshControls();
    }

    private void ToggleCalibration(TriggerPanel panel)
    {
        if (calibration != null)
        {
            CancelCalibration();
            return;
        }
        var job = new Calibration();
        calibration = (panel, job);
        panel.Prompt.Text = job.Prompt;
        RefreshControls();
    }

    private void CancelCalibration()
    {
        if (calibration is not { } active)
            return;
        active.Panel.Prompt.Text = "";
        calibration = null;
        RefreshControls();
    }

    private void SaveRanges()
    {
        try { new Settings(left.Range, right.Range).Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = $"Не удалось сохранить настройки. {ex.Message}";
        }
    }

    private void RefreshDriver()
    {
        try
        {
            busReady = DriverSetup.BusAvailable();
            status.Text = busReady ? "ViGEmBus готов. Выберите геймпад и включите коррекцию."
                : "Установите ViGEmBus, чтобы передавать скорректированный сигнал в игру.";
        }
        catch (Exception ex)
        {
            busReady = false;
            status.Text = $"ViGEmBus недоступен. {ex.Message}";
        }
        RefreshControls();
    }

    private void RefreshControls()
    {
        bool selected = sources.SelectedItem is Source;
        toggle.Enabled = !installing && !restartRequired && busReady && selected;
        toggle.Text = connecting != null ? "Отменить подключение"
            : output == null ? "Включить коррекцию" : "Выключить коррекцию";
        sources.Enabled = output == null && !installing && calibration == null;
        bus.Visible = !busReady;
        bus.Enabled = !installing && !restartRequired;
        hide.Enabled = output == null && !installing && !restartRequired;
        left.SetRangeEnabled(calibration == null);
        right.SetRangeEnabled(calibration == null);
        left.Calibrate.Text = calibration?.Panel == left ? "Отмена" : "Калибровать";
        right.Calibrate.Text = calibration?.Panel == right ? "Отмена" : "Калибровать";
        left.Calibrate.Enabled = selected && !installing && (calibration == null || calibration?.Panel == left);
        right.Calibrate.Enabled = selected && !installing && (calibration == null || calibration?.Panel == right);
    }

    private async Task InstallDriverAsync(DriverSetup setup)
    {
        installing = true;
        CancelCalibration();
        RefreshControls();
        try
        {
            var progress = new Progress<string>(message => status.Text = message);
            restartRequired = await setup.InstallAsync(progress);
            if (restartRequired)
                status.Text = $"{setup.Name} установлен. Перезагрузите Windows.";
            else if (setup == DriverSetup.ViGEmBus)
                RefreshDriver();
            else
                status.Text = "HidHide установлен. Нажмите HidHide…, чтобы открыть настройки.";
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            status.Text = "Установка отменена. Её можно запустить снова.";
        }
        catch (Exception ex)
        {
            status.Text = $"Не удалось установить {setup.Name}. {ex.Message}";
        }
        finally
        {
            installing = false;
            RefreshControls();
        }
    }

    private async Task ConfigureHidHideAsync()
    {
        string? config = DriverSetup.HidHideConfigPath();
        if (config == null)
        {
            if (MessageBox.Show(this, "Если игра видит два геймпада, HidHide может скрыть физический 8BitDo. Установить HidHide?",
                "HidHide", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                await InstallDriverAsync(DriverSetup.HidHide);
            return;
        }

        MessageBox.Show(this,
            $"Добавьте этот файл во вкладке Applications:\n{Environment.ProcessPath}\n\nВо вкладке Devices выберите физический 8BitDo и включите Enable device hiding.",
            "Настройка HidHide", MessageBoxButtons.OK, MessageBoxIcon.Information);
        try { Process.Start(new ProcessStartInfo(config) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception ex) { status.Text = ex.Message; }
    }

    private sealed record Source(int Slot)
    {
        public override string ToString() => $"XInput · слот {Slot + 1}";
    }
}
