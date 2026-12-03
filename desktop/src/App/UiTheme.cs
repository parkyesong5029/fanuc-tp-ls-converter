using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FanucConverter.App
{
    public sealed class ThemePalette
    {
        public bool IsDark;
        public Color HeaderBg;
        public Color HeaderBgEnd;
        public Color NavBg;
        public Color NavHoverBg;
        public Color NavText;
        public Color NavActiveText;
        public Color CanvasBg;
        public Color CardBg;
        public Color CardBorder;
        public Color CardShadow;
        public Color InputBg;
        public Color InputBorder;
        public Color InputFocusBorder;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentPressed;
        public Color AccentText;
        public Color Success;
        public Color SuccessHover;
        public Color SuccessPressed;
        public Color SuccessSoftBg;
        public Color SuccessSoftFg;
        public Color WarnSoftBg;
        public Color WarnSoftFg;
        public Color SecondaryBtnBg;
        public Color SecondaryBtnHover;
        public Color SecondaryBtnBorder;
        public Color SecondaryBtnText;
        public Color DisabledBg;
        public Color DisabledBorder;
        public Color DisabledText;
        public Color CodeBg;
        public Color CodeBarBg;
        public Color CodeFg;
        public Color CodeKeyword;
        public Color CodeMotion;
        public Color CodeComment;
        public Color CodeNumber;
        public Color ListBg;
        public Color ListAltRow;
        public Color ListHeaderBg;
        public Color ListHeaderFg;
        public Color ListGrid;
        public Color StatusBarBg;
        public Color StatusBarBorder;
        public Color ProgressTrack;

        public static ThemePalette CreateLight()
        {
            return new ThemePalette
            {
                IsDark = false,
                HeaderBg = Color.FromArgb(15, 23, 42),        // Slate-900 (#0F172A)
                HeaderBgEnd = Color.FromArgb(24, 34, 56),
                NavBg = Color.FromArgb(30, 41, 59),           // Slate-800 (#1E293B)
                NavHoverBg = Color.FromArgb(51, 65, 85),      // Slate-700 (#334155)
                NavText = Color.FromArgb(186, 198, 214),
                NavActiveText = Color.FromArgb(248, 250, 252),
                CanvasBg = Color.FromArgb(241, 245, 249),     // Slate-100 (#F1F5F9)
                CardBg = Color.White,
                CardBorder = Color.FromArgb(203, 213, 225),   // Slate-300 (#CBD5E1)
                CardShadow = Color.FromArgb(226, 232, 240),   // Slate-200 (#E2E8F0)
                InputBg = Color.FromArgb(248, 250, 252),      // Slate-50 (#F8FAFC)
                InputBorder = Color.FromArgb(203, 213, 225),
                InputFocusBorder = Color.FromArgb(245, 158, 11),
                TextPrimary = Color.FromArgb(15, 23, 42),     // Slate-900 (#0F172A)
                TextSecondary = Color.FromArgb(51, 65, 85),   // Slate-700 (#334155)
                TextMuted = Color.FromArgb(71, 85, 105),      // Slate-600 (#475569) >= 7:1
                Accent = Color.FromArgb(245, 158, 11),        // FANUC Amber (#F59E0B)
                AccentHover = Color.FromArgb(217, 119, 6),    // Amber-600 (#D97706)
                AccentPressed = Color.FromArgb(180, 83, 9),   // Amber-700
                AccentText = Color.FromArgb(15, 23, 42),
                Success = Color.FromArgb(22, 163, 74),        // Emerald-600 (#16A34A)
                SuccessHover = Color.FromArgb(21, 128, 61),   // Emerald-700
                SuccessPressed = Color.FromArgb(22, 101, 52),
                SuccessSoftBg = Color.FromArgb(220, 252, 231),
                SuccessSoftFg = Color.FromArgb(22, 101, 52),
                WarnSoftBg = Color.FromArgb(254, 243, 199),
                WarnSoftFg = Color.FromArgb(146, 64, 14),
                SecondaryBtnBg = Color.White,
                SecondaryBtnHover = Color.FromArgb(241, 245, 249),
                SecondaryBtnBorder = Color.FromArgb(203, 213, 225),
                SecondaryBtnText = Color.FromArgb(30, 41, 59),
                DisabledBg = Color.FromArgb(226, 232, 240),
                DisabledBorder = Color.FromArgb(203, 213, 225),
                DisabledText = Color.FromArgb(148, 163, 184),
                CodeBg = Color.FromArgb(15, 23, 42),          // #0F172A
                CodeBarBg = Color.FromArgb(30, 41, 59),       // #1E293B
                CodeFg = Color.FromArgb(226, 232, 240),
                CodeKeyword = Color.FromArgb(251, 191, 36),   // Amber-400
                CodeMotion = Color.FromArgb(56, 189, 248),    // Sky-400
                CodeComment = Color.FromArgb(134, 239, 172),  // Green-300
                CodeNumber = Color.FromArgb(196, 181, 253),   // Violet-300
                ListBg = Color.White,
                ListAltRow = Color.FromArgb(248, 250, 252),
                ListHeaderBg = Color.FromArgb(241, 245, 249),
                ListHeaderFg = Color.FromArgb(51, 65, 85),
                ListGrid = Color.FromArgb(226, 232, 240),
                StatusBarBg = Color.FromArgb(226, 232, 240),
                StatusBarBorder = Color.FromArgb(203, 213, 225),
                ProgressTrack = Color.FromArgb(226, 232, 240)
            };
        }

        public static ThemePalette CreateDark()
        {
            return new ThemePalette
            {
                IsDark = true,
                HeaderBg = Color.FromArgb(9, 14, 26),
                HeaderBgEnd = Color.FromArgb(15, 23, 42),
                NavBg = Color.FromArgb(15, 23, 42),           // #0F172A
                NavHoverBg = Color.FromArgb(30, 41, 59),      // #1E293B
                NavText = Color.FromArgb(148, 163, 184),
                NavActiveText = Color.FromArgb(248, 250, 252),
                CanvasBg = Color.FromArgb(15, 23, 42),        // MASTER.md Background #0F172A
                CardBg = Color.FromArgb(30, 41, 59),          // MASTER.md Primary #1E293B
                CardBorder = Color.FromArgb(51, 65, 85),      // MASTER.md Secondary #334155
                CardShadow = Color.FromArgb(9, 14, 26),
                InputBg = Color.FromArgb(15, 23, 42),
                InputBorder = Color.FromArgb(71, 85, 105),
                InputFocusBorder = Color.FromArgb(245, 158, 11),
                TextPrimary = Color.FromArgb(248, 250, 252),  // MASTER.md Text #F8FAFC
                TextSecondary = Color.FromArgb(203, 213, 225),
                TextMuted = Color.FromArgb(148, 163, 184),
                Accent = Color.FromArgb(245, 158, 11),        // FANUC Amber #F59E0B
                AccentHover = Color.FromArgb(251, 191, 36),
                AccentPressed = Color.FromArgb(217, 119, 6),
                AccentText = Color.FromArgb(15, 23, 42),
                Success = Color.FromArgb(34, 197, 94),        // MASTER.md CTA #22C55E
                SuccessHover = Color.FromArgb(22, 163, 74),
                SuccessPressed = Color.FromArgb(21, 128, 61),
                SuccessSoftBg = Color.FromArgb(20, 83, 45),
                SuccessSoftFg = Color.FromArgb(134, 239, 172),
                WarnSoftBg = Color.FromArgb(120, 53, 15),
                WarnSoftFg = Color.FromArgb(253, 224, 71),
                SecondaryBtnBg = Color.FromArgb(51, 65, 85),
                SecondaryBtnHover = Color.FromArgb(71, 85, 105),
                SecondaryBtnBorder = Color.FromArgb(71, 85, 105),
                SecondaryBtnText = Color.FromArgb(248, 250, 252),
                DisabledBg = Color.FromArgb(30, 41, 59),
                DisabledBorder = Color.FromArgb(51, 65, 85),
                DisabledText = Color.FromArgb(100, 116, 139),
                CodeBg = Color.FromArgb(9, 14, 26),
                CodeBarBg = Color.FromArgb(23, 32, 48),
                CodeFg = Color.FromArgb(226, 232, 240),
                CodeKeyword = Color.FromArgb(251, 191, 36),
                CodeMotion = Color.FromArgb(56, 189, 248),
                CodeComment = Color.FromArgb(134, 239, 172),
                CodeNumber = Color.FromArgb(196, 181, 253),
                ListBg = Color.FromArgb(15, 23, 42),
                ListAltRow = Color.FromArgb(22, 31, 48),
                ListHeaderBg = Color.FromArgb(30, 41, 59),
                ListHeaderFg = Color.FromArgb(203, 213, 225),
                ListGrid = Color.FromArgb(51, 65, 85),
                StatusBarBg = Color.FromArgb(9, 14, 26),
                StatusBarBorder = Color.FromArgb(30, 41, 59),
                ProgressTrack = Color.FromArgb(51, 65, 85)
            };
        }
    }

    public enum IconKind
    {
        None,
        TpToLs,
        LsToTp,
        Inspect,
        Play,
        Download,
        Folder,
        File,
        Merge,
        Copy,
        Sun,
        Moon,
        Check,
        Spark
    }

    public static class VectorIcons
    {
        public static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Draw(Graphics g, IconKind kind, RectangleF r, Color color)
        {
            if (kind == IconKind.None) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float s = Math.Min(r.Width, r.Height);

            using (Pen p = new Pen(color, Math.Max(1.5f, s * 0.115f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (SolidBrush b = new SolidBrush(color))
            {
                switch (kind)
                {
                    case IconKind.Play:
                        PointF[] tri = {
                            new PointF(r.X + s * 0.28f, r.Y + s * 0.18f),
                            new PointF(r.X + s * 0.84f, cy),
                            new PointF(r.X + s * 0.28f, r.Y + s * 0.82f)
                        };
                        g.FillPolygon(b, tri);
                        break;

                    case IconKind.Download:
                        g.DrawLine(p, cx, r.Y + s * 0.16f, cx, r.Y + s * 0.66f);
                        g.DrawLine(p, cx - s * 0.24f, r.Y + s * 0.44f, cx, r.Y + s * 0.68f);
                        g.DrawLine(p, cx + s * 0.24f, r.Y + s * 0.44f, cx, r.Y + s * 0.68f);
                        g.DrawLines(p, new[] {
                            new PointF(r.X + s * 0.16f, r.Y + s * 0.70f),
                            new PointF(r.X + s * 0.16f, r.Y + s * 0.86f),
                            new PointF(r.X + s * 0.84f, r.Y + s * 0.86f),
                            new PointF(r.X + s * 0.84f, r.Y + s * 0.70f)
                        });
                        break;

                    case IconKind.Folder:
                        g.DrawLines(p, new[] {
                            new PointF(r.X + s * 0.12f, r.Y + s * 0.24f),
                            new PointF(r.X + s * 0.42f, r.Y + s * 0.24f),
                            new PointF(r.X + s * 0.52f, r.Y + s * 0.35f),
                            new PointF(r.X + s * 0.88f, r.Y + s * 0.35f),
                            new PointF(r.X + s * 0.88f, r.Y + s * 0.82f),
                            new PointF(r.X + s * 0.12f, r.Y + s * 0.82f),
                            new PointF(r.X + s * 0.12f, r.Y + s * 0.24f)
                        });
                        break;

                    case IconKind.File:
                        g.DrawLines(p, new[] {
                            new PointF(r.X + s * 0.22f, r.Y + s * 0.14f),
                            new PointF(r.X + s * 0.60f, r.Y + s * 0.14f),
                            new PointF(r.X + s * 0.80f, r.Y + s * 0.34f),
                            new PointF(r.X + s * 0.80f, r.Y + s * 0.86f),
                            new PointF(r.X + s * 0.22f, r.Y + s * 0.86f),
                            new PointF(r.X + s * 0.22f, r.Y + s * 0.14f)
                        });
                        g.DrawLine(p, r.X + s * 0.36f, r.Y + s * 0.54f, r.X + s * 0.66f, r.Y + s * 0.54f);
                        g.DrawLine(p, r.X + s * 0.36f, r.Y + s * 0.69f, r.X + s * 0.60f, r.Y + s * 0.69f);
                        break;

                    case IconKind.TpToLs:
                        g.DrawLine(p, r.X + s * 0.14f, r.Y + s * 0.36f, r.X + s * 0.84f, r.Y + s * 0.36f);
                        g.DrawLine(p, r.X + s * 0.64f, r.Y + s * 0.18f, r.X + s * 0.84f, r.Y + s * 0.36f);
                        g.DrawLine(p, r.X + s * 0.64f, r.Y + s * 0.54f, r.X + s * 0.84f, r.Y + s * 0.36f);
                        g.DrawLine(p, r.X + s * 0.14f, r.Y + s * 0.72f, r.X + s * 0.56f, r.Y + s * 0.72f);
                        break;

                    case IconKind.LsToTp:
                        g.DrawLine(p, r.X + s * 0.16f, r.Y + s * 0.32f, r.X + s * 0.84f, r.Y + s * 0.32f);
                        g.DrawLine(p, r.X + s * 0.66f, r.Y + s * 0.16f, r.X + s * 0.84f, r.Y + s * 0.32f);
                        g.DrawLine(p, r.X + s * 0.16f, r.Y + s * 0.68f, r.X + s * 0.84f, r.Y + s * 0.68f);
                        g.DrawLine(p, r.X + s * 0.34f, r.Y + s * 0.84f, r.X + s * 0.16f, r.Y + s * 0.68f);
                        break;

                    case IconKind.Inspect:
                        g.DrawEllipse(p, r.X + s * 0.16f, r.Y + s * 0.16f, s * 0.48f, s * 0.48f);
                        g.DrawLine(p, r.X + s * 0.58f, r.Y + s * 0.58f, r.X + s * 0.86f, r.Y + s * 0.86f);
                        break;

                    case IconKind.Merge:
                        g.DrawLine(p, r.X + s * 0.22f, r.Y + s * 0.22f, cx, cy);
                        g.DrawLine(p, r.X + s * 0.78f, r.Y + s * 0.22f, cx, cy);
                        g.DrawLine(p, cx, cy, cx, r.Y + s * 0.84f);
                        g.DrawLine(p, cx - s * 0.18f, r.Y + s * 0.66f, cx, r.Y + s * 0.84f);
                        g.DrawLine(p, cx + s * 0.18f, r.Y + s * 0.66f, cx, r.Y + s * 0.84f);
                        break;

                    case IconKind.Copy:
                        g.DrawRectangle(p, r.X + s * 0.34f, r.Y + s * 0.30f, s * 0.48f, s * 0.54f);
                        g.DrawLines(p, new[] {
                            new PointF(r.X + s * 0.22f, r.Y + s * 0.66f),
                            new PointF(r.X + s * 0.18f, r.Y + s * 0.66f),
                            new PointF(r.X + s * 0.18f, r.Y + s * 0.16f),
                            new PointF(r.X + s * 0.62f, r.Y + s * 0.16f),
                            new PointF(r.X + s * 0.62f, r.Y + s * 0.24f)
                        });
                        break;

                    case IconKind.Sun:
                        g.DrawEllipse(p, cx - s * 0.20f, cy - s * 0.20f, s * 0.40f, s * 0.40f);
                        for (int i = 0; i < 8; i++)
                        {
                            double ang = i * Math.PI / 4.0;
                            float x1 = cx + (float)Math.Cos(ang) * s * 0.30f;
                            float y1 = cy + (float)Math.Sin(ang) * s * 0.30f;
                            float x2 = cx + (float)Math.Cos(ang) * s * 0.42f;
                            float y2 = cy + (float)Math.Sin(ang) * s * 0.42f;
                            g.DrawLine(p, x1, y1, x2, y2);
                        }
                        break;

                    case IconKind.Moon:
                        g.DrawArc(p, r.X + s * 0.18f, r.Y + s * 0.18f, s * 0.64f, s * 0.64f, 45, 250);
                        g.DrawArc(p, r.X + s * 0.34f, r.Y + s * 0.16f, s * 0.48f, s * 0.48f, 110, 160);
                        break;

                    case IconKind.Check:
                        g.DrawLines(p, new[] {
                            new PointF(r.X + s * 0.18f, cy),
                            new PointF(r.X + s * 0.40f, r.Y + s * 0.74f),
                            new PointF(r.X + s * 0.84f, r.Y + s * 0.26f)
                        });
                        break;
                }
            }
        }
    }

    public enum ButtonVariant
    {
        Primary,
        Success,
        Secondary,
        GhostDark
    }

    public sealed class ModernButton : Control
    {
        private ButtonVariant _variant = ButtonVariant.Secondary;
        private IconKind _icon = IconKind.None;
        private ThemePalette _theme = ThemePalette.CreateLight();
        private bool _hover;
        private bool _pressed;
        private int _radius = 7;

        public ButtonVariant Variant
        {
            get { return _variant; }
            set { _variant = value; Invalidate(); }
        }

        public IconKind Icon
        {
            get { return _icon; }
            set { _icon = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public ModernButton(string text, ButtonVariant variant, IconKind icon, int width, int height)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Text = text;
            _variant = variant;
            _icon = icon;
            Size = new Size(width, height);
            Cursor = Cursors.Hand;
            Font = new Font("Malgun Gothic", 8.8f, (variant == ButtonVariant.Primary || variant == ButtonVariant.Success) ? FontStyle.Bold : FontStyle.Regular);
            Margin = new Padding(3, 2, 3, 2);
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled) { _pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg, border, fg;
            if (!Enabled)
            {
                bg = _theme.DisabledBg;
                border = _theme.DisabledBorder;
                fg = _theme.DisabledText;
            }
            else if (_variant == ButtonVariant.Primary)
            {
                bg = _pressed ? _theme.AccentPressed : (_hover ? _theme.AccentHover : _theme.Accent);
                border = _theme.AccentHover;
                fg = _theme.AccentText;
            }
            else if (_variant == ButtonVariant.Success)
            {
                bg = _pressed ? _theme.SuccessPressed : (_hover ? _theme.SuccessHover : _theme.Success);
                border = _theme.SuccessHover;
                fg = Color.White;
            }
            else if (_variant == ButtonVariant.GhostDark)
            {
                bg = _pressed ? Color.FromArgb(71, 85, 105) : (_hover ? Color.FromArgb(51, 65, 85) : Color.FromArgb(30, 41, 59));
                border = Color.FromArgb(71, 85, 105);
                fg = Color.FromArgb(241, 245, 249);
            }
            else
            {
                bg = _pressed ? _theme.CardShadow : (_hover ? _theme.SecondaryBtnHover : _theme.SecondaryBtnBg);
                border = _hover ? _theme.Accent : _theme.SecondaryBtnBorder;
                fg = _theme.SecondaryBtnText;
            }

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = VectorIcons.RoundedRect(rect, _radius))
            using (SolidBrush br = new SolidBrush(bg))
            using (Pen pen = new Pen(Focused && Enabled ? _theme.Accent : border, Focused && Enabled ? 1.6f : 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            SizeF textSize = g.MeasureString(Text, Font);
            int iconSz = (_icon != IconKind.None) ? Math.Min(14, Height - 10) : 0;
            int gap = (_icon != IconKind.None && !string.IsNullOrEmpty(Text)) ? 6 : 0;
            float totalW = iconSz + gap + textSize.Width;
            float startX = Math.Max(6f, (Width - totalW) / 2f);

            if (_icon != IconKind.None)
            {
                RectangleF ir = new RectangleF(startX, (Height - iconSz) / 2f, iconSz, iconSz);
                VectorIcons.Draw(g, _icon, ir, fg);
            }

            using (SolidBrush tb = new SolidBrush(fg))
            {
                float tx = startX + iconSz + gap;
                float ty = (Height - textSize.Height) / 2f + 0.5f;
                g.DrawString(Text, Font, tb, tx, ty);
            }
        }
    }

    public sealed class RoundedCard : Panel
    {
        private ThemePalette _theme = ThemePalette.CreateLight();
        private int _radius = 10;
        private bool _dragHighlight;
        private bool _isCodeSurface;

        public bool DragHighlight
        {
            get { return _dragHighlight; }
            set { _dragHighlight = value; Invalidate(); }
        }

        public bool IsCodeSurface
        {
            get { return _isCodeSurface; }
            set { _isCodeSurface = value; Invalidate(); }
        }

        public RoundedCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Padding = new Padding(14, 12, 14, 12);
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;
            BackColor = _isCodeSurface ? theme.CodeBg : theme.CardBg;
            ForeColor = _isCodeSurface ? theme.CodeFg : theme.TextPrimary;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = Parent != null ? Parent.BackColor : _theme.CanvasBg;
            g.Clear(parentBg);

            // Subtle drop shadow
            Rectangle shadowRect = new Rectangle(1, 2, Width - 3, Height - 3);
            using (GraphicsPath sp = VectorIcons.RoundedRect(shadowRect, _radius))
            using (SolidBrush sb = new SolidBrush(_theme.CardShadow))
            {
                g.FillPath(sb, sp);
            }

            Rectangle rect = new Rectangle(0, 0, Width - 2, Height - 3);
            Color fillCol = _isCodeSurface ? _theme.CodeBg : _theme.CardBg;
            Color borderCol = _dragHighlight ? _theme.Accent : (_isCodeSurface ? Color.FromArgb(51, 65, 85) : _theme.CardBorder);
            using (GraphicsPath path = VectorIcons.RoundedRect(rect, _radius))
            using (SolidBrush bg = new SolidBrush(fillCol))
            using (Pen border = new Pen(borderCol, _dragHighlight ? 2f : 1f))
            {
                if (_dragHighlight) border.DashStyle = DashStyle.Dash;
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
        }
    }

    public sealed class ModernProgressBar : Control
    {
        private ThemePalette _theme = ThemePalette.CreateLight();
        private int _minimum = 0;
        private int _maximum = 100;
        private int _value = 0;
        private bool _useSuccessColor = false;

        public int Minimum { get { return _minimum; } set { _minimum = value; Invalidate(); } }
        public int Maximum { get { return _maximum; } set { _maximum = Math.Max(1, value); Invalidate(); } }
        public int Value { get { return _value; } set { _value = Math.Max(_minimum, Math.Min(_maximum, value)); Invalidate(); } }
        public bool UseSuccessColor { get { return _useSuccessColor; } set { _useSuccessColor = value; Invalidate(); } }

        public ModernProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Height = 10;
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : _theme.CardBg);

            int barH = Math.Min(10, Math.Max(6, Height - 8));
            int y = (Height - barH) / 2;
            Rectangle track = new Rectangle(0, y, Width - 1, barH);
            int rad = barH / 2;

            using (GraphicsPath tp = VectorIcons.RoundedRect(track, rad))
            using (SolidBrush tb = new SolidBrush(_theme.ProgressTrack))
            {
                g.FillPath(tb, tp);
            }

            float pct = (_maximum > _minimum) ? (float)(_value - _minimum) / (_maximum - _minimum) : 0f;
            int fillW = (int)Math.Round(track.Width * pct);
            if (fillW > 2)
            {
                Rectangle fill = new Rectangle(0, y, Math.Max(barH, fillW), barH);
                Color fillCol = _useSuccessColor || pct >= 0.999f ? _theme.Success : _theme.Accent;
                using (GraphicsPath fp = VectorIcons.RoundedRect(fill, rad))
                using (SolidBrush fb = new SolidBrush(fillCol))
                {
                    g.FillPath(fb, fp);
                }
            }
        }
    }

    public sealed class NavTabBar : Control
    {
        public sealed class NavItem
        {
            public string Title;
            public string Badge;
            public IconKind Icon;
        }

        private readonly NavItem[] _items;
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;
        private ThemePalette _theme = ThemePalette.CreateLight();

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value >= 0 && value < _items.Length && value != _selectedIndex)
                {
                    _selectedIndex = value;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public NavTabBar(NavItem[] items)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _items = items;
            Height = 44;
            Dock = DockStyle.Top;
            Cursor = Cursors.Hand;
            Font = new Font("Malgun Gothic", 9.3f, FontStyle.Bold);
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;
            Invalidate();
        }

        private Rectangle GetItemRect(int index)
        {
            int left = 18;
            int tabW = 228;
            int gap = 8;
            return new Rectangle(left + index * (tabW + gap), 4, tabW, Height - 4);
        }

        private int HitTest(Point pt)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                if (GetItemRect(i).Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitTest(e.Location);
            if (idx != _hoverIndex) { _hoverIndex = idx; Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTest(e.Location);
                if (idx >= 0) SelectedIndex = idx;
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(_theme.NavBg);

            using (Pen bottomLine = new Pen(Color.FromArgb(51, 65, 85), 1f))
            {
                g.DrawLine(bottomLine, 0, Height - 1, Width, Height - 1);
            }

            for (int i = 0; i < _items.Length; i++)
            {
                Rectangle r = GetItemRect(i);
                bool active = (i == _selectedIndex);
                bool hover = (i == _hoverIndex);

                if (active || hover)
                {
                    Rectangle bgR = new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 5);
                    using (GraphicsPath p = VectorIcons.RoundedRect(bgR, 7))
                    using (SolidBrush br = new SolidBrush(active ? Color.FromArgb(42, 56, 78) : _theme.NavHoverBg))
                    {
                        g.FillPath(br, p);
                    }
                }

                if (active)
                {
                    using (SolidBrush ab = new SolidBrush(_theme.Accent))
                    {
                        g.FillRectangle(ab, r.X + 10, Height - 3, r.Width - 20, 3);
                    }
                }

                Color fg = active ? _theme.NavActiveText : _theme.NavText;
                Color icCol = active ? _theme.Accent : _theme.NavText;

                RectangleF ir = new RectangleF(r.X + 14, r.Y + (r.Height - 15) / 2f, 15, 15);
                VectorIcons.Draw(g, _items[i].Icon, ir, icCol);

                using (SolidBrush tb = new SolidBrush(fg))
                {
                    SizeF sz = g.MeasureString(_items[i].Title, Font);
                    g.DrawString(_items[i].Title, Font, tb, r.X + 36, r.Y + (r.Height - sz.Height) / 2f);
                }

                if (!string.IsNullOrEmpty(_items[i].Badge))
                {
                    using (Font bf = new Font("Segoe UI", 7.3f, FontStyle.Bold))
                    {
                        SizeF bsz = g.MeasureString(_items[i].Badge, bf);
                        int bw = (int)Math.Ceiling(bsz.Width) + 10;
                        int bh = 18;
                        Rectangle br = new Rectangle(r.Right - bw - 10, r.Y + (r.Height - bh) / 2, bw, bh);
                        using (GraphicsPath bp = VectorIcons.RoundedRect(br, 5))
                        using (SolidBrush bbg = new SolidBrush(active ? _theme.Accent : Color.FromArgb(51, 65, 85)))
                        using (SolidBrush bfg = new SolidBrush(active ? Color.FromArgb(15, 23, 42) : Color.FromArgb(203, 213, 225)))
                        {
                            g.FillPath(bbg, bp);
                            g.DrawString(_items[i].Badge, bf, bfg, br.X + 5, br.Y + 2);
                        }
                    }
                }
            }
        }
    }

    public sealed class KpiTile : Control
    {
        private string _label;
        private string _value;
        private Color _accentColor;
        private ThemePalette _theme = ThemePalette.CreateLight();

        public string LabelText { get { return _label; } set { _label = value; Invalidate(); } }
        public string ValueText { get { return _value; } set { _value = value; Invalidate(); } }
        public Color AccentColor { get { return _accentColor; } set { _accentColor = value; Invalidate(); } }

        public KpiTile(string label, string value, Color accent)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _label = label;
            _value = value;
            _accentColor = accent;
            Height = 46;
            Margin = new Padding(0, 0, 8, 0);
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : _theme.CanvasBg);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = VectorIcons.RoundedRect(rect, 8))
            using (SolidBrush bg = new SolidBrush(_theme.CardBg))
            using (Pen border = new Pen(_theme.CardBorder, 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            // Left semantic accent indicator bar
            using (SolidBrush ab = new SolidBrush(_accentColor))
            {
                g.FillRectangle(ab, 1, 8, 3, Height - 16);
            }

            using (Font lf = new Font("Malgun Gothic", 7.9f, FontStyle.Regular))
            using (Font vf = new Font("Malgun Gothic", 10.0f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, _label, lf, new Rectangle(12, 5, Width - 16, 16), _theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, _value, vf, new Rectangle(12, 22, Width - 16, 20), _theme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }
    }

    public static class LsSyntaxHighlighter
    {
        private static readonly Regex SectionRx = new Regex(@"^\s*/(?:PROG|ATTR|APPL|MN|POS|END)\b.*$", RegexOptions.Multiline | RegexOptions.Compiled);
        private static readonly Regex CommentRx = new Regex(@"!.*$", RegexOptions.Multiline | RegexOptions.Compiled);
        private static readonly Regex MotionRx = new Regex(@"(?m)^\s*\d+:(?:J|L|C|A)\b", RegexOptions.Compiled);
        private static readonly Regex KeywordRx = new Regex(@"\b(?:CALL|JMP|LBL|IF|THEN|ELSE|ENDIF|FOR|ENDFOR|WAIT|OVERRIDE|UFRAME_NUM|UTOOL_NUM|RUN|PAUSE|ABORT|END|FINE|CNT\d*)\b", RegexOptions.Compiled);

        public static void ApplyHighlight(RichTextBox rtb, string code, ThemePalette theme)
        {
            rtb.SuspendLayout();
            try
            {
                rtb.Clear();
                rtb.BackColor = theme.CodeBg;
                rtb.ForeColor = theme.CodeFg;
                if (string.IsNullOrEmpty(code)) return;

                string norm = code.Replace("\r\n", "\n");
                rtb.Text = norm;

                // Keep highlighting fast for large files (highlight first 25,000 chars)
                string target = norm.Length > 25000 ? norm.Substring(0, 25000) : norm;

                rtb.SelectAll();
                rtb.SelectionColor = theme.CodeFg;

                ApplyRegexColor(rtb, target, KeywordRx, theme.CodeKeyword);
                ApplyRegexColor(rtb, target, MotionRx, theme.CodeMotion);
                ApplyRegexColor(rtb, target, SectionRx, theme.Accent);
                ApplyRegexColor(rtb, target, CommentRx, theme.CodeComment);

                rtb.Select(0, 0);
            }
            finally
            {
                rtb.ResumeLayout();
            }
        }

        private static void ApplyRegexColor(RichTextBox rtb, string text, Regex rx, Color color)
        {
            foreach (Match m in rx.Matches(text))
            {
                rtb.Select(m.Index, m.Length);
                rtb.SelectionColor = color;
            }
        }
    }
}
