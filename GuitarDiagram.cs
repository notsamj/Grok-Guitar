using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GrokGuitar
{
    internal sealed class GuitarDiagram : Control
    {
        private static readonly Color Highlight = Color.FromArgb(125, 234, 184);
        private static readonly string[] Notes = { "E2", "A2", "D3", "G3", "B3", "E4" };
        private int activeString = -1;

        public GuitarDiagram()
        {
            DoubleBuffered = true;
            AccessibleName = "Denver DC34N front view";
        }

        public void HighlightString(int index)
        {
            if (activeString == index)
                return;
            activeString = index;
            AccessibleDescription = index < 0 ? "No string selected" : $"{Notes[index]} tuning peg highlighted";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = System.Math.Min(Width / 226f, Height / 410f);
            if (scale <= 0)
                return;
            g.TranslateTransform((Width - 226 * scale) / 2, (Height - 410 * scale) / 2);
            g.ScaleTransform(scale, scale);
            using var wood = new LinearGradientBrush(new Rectangle(45, 238, 136, 145),
                Color.FromArgb(243, 197, 128), Color.FromArgb(171, 101, 57), 36);
            using var trim = new Pen(Color.FromArgb(102, 59, 39), 3);
            using var walnut = new SolidBrush(Color.FromArgb(106, 63, 44));
            using var dark = new SolidBrush(Color.FromArgb(49, 35, 31));
            using var ivory = new SolidBrush(Color.FromArgb(234, 217, 179));
            using var mint = new SolidBrush(Highlight);
            using var muted = new SolidBrush(Color.FromArgb(170, 183, 199));
            using var rosette = new Pen(Color.FromArgb(120, 67, 40), 3);
            using var fret = new Pen(Color.FromArgb(139, 115, 92));
            using var caption = new Font("Segoe UI", 11, FontStyle.Bold, GraphicsUnit.Pixel);
            using var pegLabel = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
            using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            using var body = new GraphicsPath();
            body.AddBezier(113, 241, 69, 220, 54, 246, 61, 274);
            body.AddBezier(61, 274, 70, 295, 43, 308, 44, 338);
            body.AddBezier(44, 338, 44, 393, 182, 393, 182, 338);
            body.AddBezier(182, 338, 183, 308, 156, 295, 165, 274);
            body.AddBezier(165, 274, 172, 246, 157, 220, 113, 241);
            body.CloseFigure();
            g.FillPath(wood, body);
            g.DrawPath(trim, body);
            g.FillEllipse(dark, 91, 268, 44, 44);
            g.DrawEllipse(rosette, 87, 264, 52, 52);
            g.DrawEllipse(rosette, 91, 268, 44, 44);
            g.FillRectangle(walnut, 80, 337, 66, 12);
            g.FillRectangle(dark, 94, 104, 38, 162);
            g.FillPolygon(walnut, new[] { new Point(82, 24), new Point(94, 15), new Point(132, 15),
                new Point(144, 24), new Point(135, 91), new Point(132, 106), new Point(94, 106), new Point(91, 91) });
            g.FillRectangle(dark, 92, 27, 16, 63);
            g.FillRectangle(dark, 118, 27, 16, 63);
            g.FillRectangle(ivory, 94, 104, 38, 4);
            g.FillRectangle(ivory, 93, 337, 40, 3);
            for (int y = 125, gap = 18; y < 266; y += gap, gap = System.Math.Max(7, gap - 1))
                g.DrawLine(fret, 94, y, 132, y);

            for (int i = 0; i < Notes.Length; i++)
                if (i != activeString)
                    DrawStringAndPeg(i, false);
            if (activeString >= 0)
                DrawStringAndPeg(activeString, true);
            g.DrawString("Denver DC34N  •  Front view", caption, muted, 113, 396, centered);

            void DrawStringAndPeg(int index, bool active)
            {
                bool bass = index < 3;
                int pegY = 81 - 22 * (bass ? index : 5 - index);
                int knobX = bass ? 68 : 158;
                int rollerX = bass ? 101 : 125;
                int stringX = 98 + 6 * index;
                using var line = new Pen(active ? Highlight : Color.FromArgb(171, 190, 178, 154), active ? 2.5f : 1);
                g.DrawLine(line, knobX, pegY, rollerX, pegY);
                g.DrawLines(line, new[] { new Point(rollerX, pegY), new Point(stringX, 106), new Point(stringX, 339) });
                g.FillEllipse(active ? mint : ivory, knobX - 7, pegY - 5, 14, 10);
                g.DrawString(Notes[index], pegLabel, active ? mint : muted, bass ? 45 : 181, pegY, centered);
            }
        }
    }
}
