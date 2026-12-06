using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Windows.Forms;

namespace GrokGuitar
{
    internal sealed class TunerForm : Form
    {
        private static readonly Color Background = Color.FromArgb(20, 23, 29);
        private static readonly Color Surface = Color.FromArgb(33, 39, 48);
        private static readonly Color Ink = Color.FromArgb(242, 245, 249);
        private static readonly Color Muted = Color.FromArgb(170, 183, 199);
        private static readonly Color Mint = Color.FromArgb(125, 234, 184);
        private const int DefaultUpdatesPerSecond = 2;
        private const int PitchHoldMilliseconds = 2000;
        private static readonly int[] UpdateRates = { 1, 2, 4, 8, 15 };
        private static readonly string RateFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Grok Guitar", "display-rate.txt");
        private static readonly (string Note, double Hz)[] Strings =
        {
            ("E2", 82.4069), ("A2", 110), ("D3", 146.8324),
            ("G3", 195.9977), ("B3", 246.9417), ("E4", 329.6276)
        };

        private readonly ComboBox inputs = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 235 };
        private readonly ComboBox displayRate = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 94 };
        private readonly Button listen = MakeButton("Start listening");
        private readonly Button replay = MakeButton("Replay mic audio");
        private readonly Label status = MakeLabel("Choose a microphone, then start listening.", 11, Muted);
        private readonly InputMeter inputMeter = new InputMeter { Dock = DockStyle.Fill, BackColor = Surface };
        private readonly GuitarDiagram guitar = new GuitarDiagram { Dock = DockStyle.Fill, BackColor = Surface };
        private readonly Meter meter = new Meter { Dock = DockStyle.Fill, BackColor = Surface };
        private readonly Button[] targets = new Button[Strings.Length + 1];
        private readonly Timer timer = new Timer { Interval = 25 };
        private readonly Timer replayTimer = new Timer();
        private readonly RecentAudio recent = new RecentAudio();
        private readonly PitchDetector detector = new PitchDetector();
        private readonly short[] frame = new short[PitchDetector.FrameSize];
        private Microphone? mic;
        private SoundPlayer? player;
        private MemoryStream? playbackWave;
        private int filled, selected, lastDetected = -1;
        private double? previous;
        private long nextDisplayUpdate, lastPitchAt;

        private sealed class Input
        {
            public uint Id { get; }
            private readonly string name;
            public Input(uint id, string name) { Id = id; this.name = name; }
            public override string ToString() => name;
        }

        public TunerForm()
        {
            Text = "Grok Guitar";
            ClientSize = new Size(935, 660);
            MinimumSize = new Size(760, 555);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Background;
            ForeColor = Ink;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 11);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(26), RowCount = 7, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            Controls.Add(layout);
            layout.Controls.Add(MakeLabel("Guitar tuner", 28, Ink), 0, 0);
            var settings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settings.Controls.Add(MakeLabel("Standard tuning   •   A4 = 440 Hz", 11, Muted), 0, 0);
            settings.Controls.Add(MakeLabel("Pitch refresh", 11, Muted), 1, 0);
            displayRate.AccessibleName = "Pitch readout updates per second";
            foreach (int rate in UpdateRates)
                displayRate.Items.Add($"{rate} Hz");
            displayRate.SelectedIndex = Array.IndexOf(UpdateRates, ReadDisplayRate());
            displayRate.SelectedIndexChanged += (_, _) =>
            {
                nextDisplayUpdate = 0;
                SaveDisplayRate(UpdateRates[displayRate.SelectedIndex]);
            };
            settings.Controls.Add(displayRate, 2, 0);
            layout.Controls.Add(settings, 0, 1);
            var instruments = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            instruments.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            instruments.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            instruments.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            instruments.Controls.Add(meter, 0, 0);
            instruments.Controls.Add(guitar, 1, 0);
            layout.Controls.Add(instruments, 0, 2);

            var strings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = targets.Length, RowCount = 1, Margin = new Padding(0, 7, 0, 5) };
            strings.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < targets.Length; i++)
            {
                int selection = i;
                strings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / targets.Length));
                var button = MakeButton(i == 0 ? "Auto" : Strings[i - 1].Note);
                button.Dock = DockStyle.Fill;
                button.Click += (_, _) => SelectTarget(selection);
                strings.Controls.Add(button, i, 0);
                targets[i] = button;
            }
            layout.Controls.Add(strings, 0, 3);
            layout.Controls.Add(inputMeter, 0, 4);

            var audio = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            audio.Controls.Add(MakeLabel("Input", 11, Muted));
            inputs.AccessibleName = "Microphone input";
            foreach (var device in Microphone.Inputs())
                inputs.Items.Add(new Input(device.Id, device.Name));
            inputs.SelectedIndex = 0;
            audio.Controls.Add(inputs);
            listen.AutoSize = true;
            audio.Controls.Add(listen);
            replay.AutoSize = true;
            replay.Enabled = false;
            audio.Controls.Add(replay);
            layout.Controls.Add(audio, 0, 5);
            status.Dock = DockStyle.Fill;
            layout.Controls.Add(status, 0, 6);

            SelectTarget(0);
            listen.Click += (_, _) => ToggleListening();
            replay.Click += (_, _) => ToggleReplay();
            timer.Tick += (_, _) => ReadInput();
            replayTimer.Tick += (_, _) => StopReplay();
            FormClosed += (_, _) =>
            {
                StopListening();
                StopReplay();
                timer.Dispose();
                replayTimer.Dispose();
            };
        }

        private static Button MakeButton(string title) => new Button
        {
            Text = title, BackColor = Surface, ForeColor = Ink, FlatStyle = FlatStyle.Flat,
            Height = 34, Cursor = Cursors.Hand, UseVisualStyleBackColor = false
        };

        private static Label MakeLabel(string title, float size, Color color) => new Label
        {
            Text = title, AutoSize = true, ForeColor = color, Font = new Font("Segoe UI", size)
        };

        private static int ReadDisplayRate()
        {
            try
            {
                if (int.TryParse(File.ReadAllText(RateFile), out int rate) && Array.IndexOf(UpdateRates, rate) >= 0)
                    return rate;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return DefaultUpdatesPerSecond;
        }

        private static void SaveDisplayRate(int rate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RateFile)!);
                File.WriteAllText(RateFile, rate.ToString());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void SelectTarget(int selection)
        {
            selected = selection;
            lastDetected = -1;
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i].BackColor = i == selected ? Mint : Surface;
                targets[i].ForeColor = i == selected ? Background : Ink;
            }
            RefreshPitch(Environment.TickCount64, force: true);
        }

        private void ToggleListening()
        {
            if (mic != null)
            {
                StopListening();
                status.Text = "Microphone off.";
                return;
            }
            try
            {
                mic = new Microphone(((Input)inputs.SelectedItem).Id);
                recent.Clear();
                nextDisplayUpdate = 0;
                replay.Enabled = false;
                inputs.Enabled = false;
                listen.Text = "Stop listening";
                status.Text = "Listening • Pluck one string and let it ring.";
                inputMeter.UpdateLevel(true, 0);
                timer.Start();
            }
            catch (InvalidOperationException error)
            {
                status.Text = error.Message;
            }
        }

        private void StopListening()
        {
            timer.Stop();
            mic?.Dispose();
            mic = null;
            filled = 0;
            lastDetected = -1;
            previous = null;
            nextDisplayUpdate = 0;
            inputs.Enabled = true;
            listen.Text = "Start listening";
            inputMeter.UpdateLevel(false, 0);
            ShowPitch(null);
        }

        private void ToggleReplay()
        {
            if (player != null)
            {
                StopReplay();
                return;
            }
            if (recent.Count == 0)
                return;

            StopListening();
            try
            {
                playbackWave = recent.CreateWave();
                player = new SoundPlayer(playbackWave);
                player.Load();
                player.Play();
                listen.Enabled = false;
                inputs.Enabled = false;
                replay.Text = "Stop replay";
                double seconds = (double)recent.Count / PitchDetector.SampleRate;
                status.Text = $"Replaying {seconds:0.0} seconds of microphone audio.";
                replayTimer.Interval = (int)Math.Ceiling(seconds * 1000) + 100;
                replayTimer.Start();
            }
            catch (Exception error) when (error is InvalidOperationException || error is IOException || error is TimeoutException)
            {
                StopReplay();
                status.Text = "Could not replay microphone audio.";
            }
        }

        private void StopReplay()
        {
            replayTimer.Stop();
            if (player == null)
                return;
            player.Stop();
            player.Dispose();
            player = null;
            playbackWave?.Dispose();
            playbackWave = null;
            replay.Text = "Replay mic audio";
            inputs.Enabled = true;
            listen.Enabled = true;
            status.Text = "Microphone off. Start listening to tune again.";
        }

        private void ReadInput()
        {
            bool changed = false;
            int peak = 0;
            try
            {
                mic?.Read((samples, count) =>
                {
                    recent.Append(samples, count);
                    for (int i = 0; i < count; i++)
                        peak = Math.Max(peak, Math.Abs((int)samples[i]));
                    Array.Copy(frame, count, frame, 0, frame.Length - count);
                    Array.Copy(samples, 0, frame, frame.Length - count, count);
                    filled = Math.Min(frame.Length, filled + count);
                    changed |= count > 0;
                });
            }
            catch (InvalidOperationException error)
            {
                StopListening();
                status.Text = error.Message;
                return;
            }
            if (changed)
            {
                replay.Enabled = true;
                inputMeter.UpdateLevel(true, peak);
            }
            long now = Environment.TickCount64;
            if (changed && filled >= frame.Length && detector.Detect(frame) is double pitch)
            {
                if (previous.HasValue && now - lastPitchAt < 250 && Math.Abs(Cents(pitch, previous.Value)) < 35)
                    pitch = 0.55 * pitch + 0.45 * previous.Value;
                previous = pitch;
                lastPitchAt = now;
            }
            RefreshPitch(now);
        }

        private void RefreshPitch(long now, bool force = false)
        {
            if (!force && now < nextDisplayUpdate)
                return;

            nextDisplayUpdate = now + 1000 / UpdateRates[displayRate.SelectedIndex];
            bool held = now - lastPitchAt >= 250;
            double? pitch = now - lastPitchAt < PitchHoldMilliseconds ? previous : null;
            ShowPitch(pitch, held && pitch.HasValue);
        }

        private static double Cents(double measured, double reference) => 1200 * Math.Log2(measured / reference);

        private void ShowPitch(double? pitch, bool held = false)
        {
            int index = selected - 1;
            if (pitch.HasValue && index < 0)
            {
                index = 0;
                for (int i = 1; i < Strings.Length; i++)
                    if (Math.Abs(Cents(pitch.Value, Strings[i].Hz)) < Math.Abs(Cents(pitch.Value, Strings[index].Hz)))
                        index = i;
                lastDetected = index;
            }
            guitar.HighlightString(index >= 0 ? index : lastDetected);
            string note = index < 0 ? "—" : Strings[index].Note;
            double? offset = pitch.HasValue ? Cents(pitch.Value, Strings[index].Hz) : (double?)null;
            string detail = pitch.HasValue
                ? $"{pitch.Value:0.0} Hz   /   {Strings[index].Hz:0.0} Hz target{(held ? "   •   Last reading" : "")}"
                : "Waiting for a note";
            if (meter.Note == note && meter.Detail == detail && meter.Offset == offset)
                return;
            meter.Note = note;
            meter.Offset = offset;
            meter.Detail = detail;
            meter.Invalidate();
        }

        private sealed class InputMeter : Control
        {
            private bool listening;
            private double decibels = double.NegativeInfinity;
            private double visibleLevel;

            public InputMeter() => DoubleBuffered = true;

            public void UpdateLevel(bool active, int peak)
            {
                listening = active;
                decibels = peak == 0 ? double.NegativeInfinity : 20 * Math.Log10(peak / 32768.0);
                double level = Math.Clamp((decibels + 65) / 65, 0, 1);
                visibleLevel = active ? Math.Max(level, visibleLevel - 0.045) : 0;
                AccessibleName = active ? "Listening. Microphone peak level" : "Microphone off";
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float scale = DeviceDpi / 96f;
                using var label = new Font("Segoe UI", 10, FontStyle.Bold);
                using var value = new Font("Segoe UI", 10);
                using var mint = new SolidBrush(Mint);
                using var muted = new SolidBrush(Muted);
                using var track = new SolidBrush(Color.FromArgb(58, 68, 83));
                using var halo = new SolidBrush(Color.FromArgb(48, 125, 234, 184));
                using var amber = new SolidBrush(Color.FromArgb(255, 195, 118));
                using var danger = new SolidBrush(Color.FromArgb(255, 128, 128));
                using var right = new StringFormat { Alignment = StringAlignment.Far };
                if (listening)
                    g.FillEllipse(halo, 11 * scale, 10 * scale, 20 * scale, 20 * scale);
                g.FillEllipse(listening ? mint : muted, 16 * scale, 15 * scale, 10 * scale, 10 * scale);
                g.DrawString(listening ? "LISTENING" : "MIC OFF", label, listening ? mint : muted, 37 * scale, 10 * scale);
                string level = "Microphone level";
                if (listening)
                {
                    string reading = double.IsNegativeInfinity(decibels) ? "No signal" : $"{decibels:0} dBFS";
                    string hint = decibels >= -0.1 ? "Clipping" : decibels < -45 ? "Low input" : "Microphone peak";
                    level = $"{hint}  •  {reading}";
                }
                g.DrawString(level, value, muted, Width - 15 * scale, 10 * scale, right);
                float barWidth = Math.Max(0, Width - 32 * scale);
                g.FillRectangle(track, 16 * scale, 39 * scale, barWidth, 9 * scale);
                Brush fill = decibels >= -0.1 ? danger : decibels < -45 ? amber : mint;
                g.FillRectangle(fill, 16 * scale, 39 * scale, barWidth * (float)visibleLevel, 9 * scale);
            }
        }

        private sealed class Meter : Control
        {
            public string Note = "—";
            public string Detail = "";
            public double? Offset;
            public Meter() => DoubleBuffered = true;

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float width = Width;
                float height = Height;
                float scale = DeviceDpi / 96f;
                float center = width / 2;
                float span = width * 0.36f;
                float rail = height * 0.63f;
                using var noteFont = new Font("Segoe UI", 37, FontStyle.Bold);
                using var bodyFont = new Font("Segoe UI", 11);
                using var labelFont = new Font("Segoe UI", 9, FontStyle.Bold);
                using var ink = new SolidBrush(Ink);
                using var muted = new SolidBrush(Muted);
                using var mint = new SolidBrush(Mint);
                using var amber = new SolidBrush(Color.FromArgb(255, 195, 118));
                using var tick = new Pen(Color.FromArgb(94, 111, 130), scale);
                using var guide = new Pen(Mint, 2 * scale);
                using var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

                g.DrawString(Note, noteFont, ink, center, height * 0.20f, align);
                g.DrawString(Detail, bodyFont, muted, center, height * 0.39f, align);
                g.DrawLine(tick, center - span, rail, center + span, rail);
                for (int i = -5; i <= 5; i++)
                {
                    float x = center + span * i / 5;
                    float length = (i == 0 ? 13 : 6) * scale;
                    g.DrawLine(i == 0 ? guide : tick, x, rail - length, x, rail + length);
                }
                g.DrawString("FLAT", labelFont, muted, center - span, rail + 24 * scale, align);
                g.DrawString("SHARP", labelFont, muted, center + span, rail + 24 * scale, align);
                if (Offset is double cents)
                {
                    bool inTune = Math.Abs(cents) <= 3;
                    Brush color = inTune ? mint : amber;
                    float x = center + span * (float)Math.Clamp(cents / 50, -1, 1);
                    float radius = 8 * scale;
                    g.FillEllipse(color, x - radius, rail - radius, 2 * radius, 2 * radius);
                    string direction = inTune ? "IN TUNE" : cents < 0 ? "TUNE UP" : "TUNE DOWN";
                    g.DrawString($"{direction}   {cents:+0.0;-0.0;0.0} cents", labelFont, color, center, rail + 24 * scale, align);
                }
            }
        }
    }
}
