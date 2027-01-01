// Aspetto: nero, verde fosforescente e pioggia di caratteri, confinata alla testata per non disturbare la lettura.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    public static class Tema
    {
        public static readonly Color Sfondo = Color.FromArgb(3, 8, 5), Riga = Color.FromArgb(7, 17, 11), Bordo = Color.FromArgb(0, 78, 32),
            Scelta = Color.FromArgb(0, 74, 34), Neon = Color.FromArgb(0, 255, 102), Testo = Color.FromArgb(190, 255, 208),
            Tenue = Color.FromArgb(96, 178, 122), Ambra = Color.FromArgb(255, 196, 64), Ciano = Color.FromArgb(64, 224, 255);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr h, int attributo, ref int valore, int dimensione);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string tema, string id);
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        static extern int ModoScuro(int modo);
        [DllImport("user32.dll")]
        static extern bool SystemParametersInfoW(int azione, int p, out int valore, int f);

        public static Font Carattere(float punti, FontStyle stile)
        {
            foreach (string nome in new[] { "Cascadia Mono", "Consolas" })
            {
                Font f = new Font(nome, punti, stile);
                if (f.Name == nome) return f;
                f.Dispose();
            }
            return new Font(FontFamily.GenericMonospace, punti, stile);
        }

        public static void Prepara()
        {
            try { ModoScuro(2); }
            catch (EntryPointNotFoundException) { } // Windows più vecchi: barre di scorrimento chiare
        }

        public static void BarraTitolo(Form f)
        {
            int si = 1;
            DwmSetWindowAttribute(f.Handle, 20, ref si, 4);
        }

        public static void BarreScure(Control c) { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }

        /// <summary>Rispetta chi ha disattivato le animazioni in Windows.</summary>
        public static bool Animazioni()
        {
            int si;
            return !SystemParametersInfoW(0x1042, 0, out si, 0) || si != 0;
        }

        public static Icon Icona()
        {
            using (Bitmap b = Disegno(32)) return Icon.FromHandle(b.GetHicon());
        }

        public static Bitmap Disegno(int lato)
        {
            Bitmap b = new Bitmap(lato, lato);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font("Consolas", 19, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Pen p = new Pen(Neon, 2))
            using (Brush n = new SolidBrush(Neon))
            {
                g.ScaleTransform(lato / 32f, lato / 32f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Sfondo);
                g.DrawRectangle(p, 1, 1, 29, 29);
                g.DrawString(">_", f, n, 2, 4);
            }
            return b;
        }
    }

    public class Testata : Control
    {
        class Goccia { public float Y, Velocita; public int Scia; public char[] Segni; }

        const string Alfabeto = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉ0123456789<>*+=:";
        readonly Random caso = new Random();
        readonly List<Goccia> gocce = new List<Goccia>();
        readonly Timer timer = new Timer();
        readonly Queue<long> storia = new Queue<long>();
        readonly Font titolo = Tema.Carattere(20f, FontStyle.Bold), piccolo = Tema.Carattere(10f, FontStyle.Regular);
        readonly Font segni = new Font("MS Gothic", 10f);
        readonly SolidBrush[] scia;
        readonly float k;
        int battito;
        public string Sotto = "";
        public string Velocita = "";

        public Testata(float k)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Top;
            Height = (int)(104 * k);
            BackColor = Tema.Sfondo;
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            scia = Enumerable.Range(0, 9).Select(i => new SolidBrush(i == 0 ? Color.FromArgb(200, 255, 215) : Color.FromArgb(0, 190 - i * 19, 72 - i * 7))).ToArray();
            timer.Interval = 80;
            timer.Tick += delegate
            {
                Form f = FindForm();
                if (f == null || f.WindowState == FormWindowState.Minimized) return;
                Avanza();
                Invalidate();
            };
            timer.Enabled = Tema.Animazioni();
        }

        public void Campione(long byteAlSecondo)
        {
            storia.Enqueue(byteAlSecondo);
            if (storia.Count > 60) storia.Dequeue();
            Invalidate();
        }

        Goccia Nuova(bool sparsa)
        {
            return new Goccia
            {
                Y = sparsa ? caso.Next(-10, 10) : -caso.Next(0, 8), Velocita = 0.25f + (float)caso.NextDouble() * 0.55f, Scia = caso.Next(5, 9),
                Segni = Enumerable.Range(0, 16).Select(i => Alfabeto[caso.Next(Alfabeto.Length)]).ToArray()
            };
        }

        void Avanza()
        {
            battito++;
            int righe = (int)(Height / (15 * k)) + 1;
            for (int i = 0; i < gocce.Count; i++)
            {
                gocce[i].Y += gocce[i].Velocita;
                if (gocce[i].Y - gocce[i].Scia > righe) gocce[i] = Nuova(false);
                else if (caso.Next(12) == 0) gocce[i].Segni[caso.Next(16)] = Alfabeto[caso.Next(Alfabeto.Length)];
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float passo = 15 * k;
            while (gocce.Count < Width / passo) gocce.Add(Nuova(true));
            for (int c = 0; c < gocce.Count && c * passo < Width; c++)
                for (int i = 0; i < gocce[c].Scia; i++)
                {
                    int r = (int)gocce[c].Y - i;
                    if (r >= 0 && r * passo < Height) g.DrawString(gocce[c].Segni[r % 16].ToString(), segni, scia[i], c * passo, r * passo);
                }

            // Fondo quasi pieno dietro al titolo e al grafico: la pioggia non deve coprire il testo.
            int sinistra = (int)(560 * k), destra = (int)(270 * k);
            Rectangle a = new Rectangle(0, 0, sinistra, Height), b = new Rectangle(Width - destra, 0, destra, Height);
            Color pieno = Color.FromArgb(238, Tema.Sfondo), vuoto = Color.FromArgb(0, Tema.Sfondo);
            using (LinearGradientBrush s = new LinearGradientBrush(a, pieno, vuoto, 0f))
            {
                s.Blend = new Blend { Factors = new[] { 0f, 0f, 1f }, Positions = new[] { 0f, 0.8f, 1f } };
                g.FillRectangle(s, a);
            }
            if (Width > sinistra + destra)
            {
                using (SolidBrush s = new SolidBrush(pieno)) g.FillRectangle(s, b);
                Grafico(g, b);
            }

            int x = (int)(20 * k), y = (int)(20 * k);
            string t = Lingua.T("COSA STA FACENDO IL MIO PC?", "WHAT IS MY PC DOING?");
            using (SolidBrush alone = new SolidBrush(Color.FromArgb(34, Tema.Neon)))
            using (SolidBrush pieno2 = new SolidBrush(Tema.Neon))
            using (SolidBrush tenue = new SolidBrush(Tema.Testo))
            {
                for (int d = -2; d <= 2; d++) { g.DrawString(t, titolo, alone, x + d, y); g.DrawString(t, titolo, alone, x, y + d); }
                g.DrawString(t, titolo, pieno2, x, y);
                g.DrawString("> " + Sotto + ((battito / 7) % 2 == 0 ? "_" : ""), piccolo, tenue, x + 2 * k, y + 42 * k);
            }
            using (Pen p = new Pen(Tema.Neon)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        void Grafico(Graphics g, Rectangle b)
        {
            using (SolidBrush s = new SolidBrush(Tema.Testo)) g.DrawString(Velocita, piccolo, s, b.X + 10 * k, 14 * k);
            RectangleF r = new RectangleF(b.X + 12 * k, 42 * k, b.Width - 28 * k, 46 * k);
            using (Pen p = new Pen(Tema.Bordo)) g.DrawLine(p, r.X, r.Bottom, r.Right, r.Bottom);
            if (storia.Count < 2) return;
            float massimo = Math.Max(10240f, storia.Max());
            long[] v = storia.ToArray();
            List<PointF> punti = new List<PointF>();
            for (int i = 0; i < v.Length; i++)
                punti.Add(new PointF(r.Right - (v.Length - 1 - i) * r.Width / 59f, r.Bottom - v[i] / massimo * r.Height));
            List<PointF> area = new List<PointF>(punti) { new PointF(r.Right, r.Bottom), new PointF(punti[0].X, r.Bottom) };
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush s = new SolidBrush(Color.FromArgb(46, Tema.Neon))) g.FillPolygon(s, area.ToArray());
            using (Pen p = new Pen(Tema.Neon, 1.6f * k)) g.DrawLines(p, punti.ToArray());
            g.SmoothingMode = SmoothingMode.Default;
        }

        protected override void Dispose(bool tutto)
        {
            if (tutto)
            {
                timer.Dispose(); titolo.Dispose(); piccolo.Dispose(); segni.Dispose();
                foreach (SolidBrush s in scia) s.Dispose();
            }
            base.Dispose(tutto);
        }
    }

    public class ListaMatrix : ListView
    {
        public ListaMatrix(float k)
        {
            DoubleBuffered = true;
            OwnerDraw = true;
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = false;
            BorderStyle = BorderStyle.None;
            Dock = DockStyle.Fill;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            BackColor = Tema.Sfondo;
            ForeColor = Tema.Testo;
            SmallImageList = new ImageList { ImageSize = new Size(1, (int)(27 * k)) }; // altezza delle righe
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Tema.BarreScure(this); }

        // La prima colonna occupa lo spazio che resta: niente zone scoperte né scorrimento orizzontale.
        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            Adatta();
            // Ancora dopo il ridisegno: altrimenti resta una barra orizzontale quando compare quella verticale.
            if (IsHandleCreated) BeginInvoke((Action)delegate
            {
                if (Columns.Count > 0 && Columns[0].Width > 1) Columns[0].Width--;
                Adatta();
            });
        }

        void Adatta()
        {
            if (Columns.Count == 0) return;
            int altre = 0;
            for (int i = 1; i < Columns.Count; i++) altre += Columns[i].Width;
            int larga = Math.Max(120, ClientSize.Width - altre);
            if (Columns[0].Width != larga) Columns[0].Width = larga;
        }

        static void Scrivi(Graphics g, string t, Font f, Rectangle r, Color c, HorizontalAlignment a)
        {
            r.Inflate(-6, 0);
            TextRenderer.DrawText(g, t, f, r, c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                | (a == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left));
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (SolidBrush s = new SolidBrush(Tema.Riga)) e.Graphics.FillRectangle(s, e.Bounds);
            using (Pen p = new Pen(Tema.Bordo)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            Scrivi(e.Graphics, e.Header.Text.ToUpper(), Font, e.Bounds, Tema.Neon, e.Header.TextAlign);
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            Rectangle r = e.Bounds;
            if (e.ColumnIndex == 0) r.Width = Columns[0].Width;
            Color fondo = e.Item.Selected ? Tema.Scelta : e.ItemIndex % 2 == 0 ? Tema.Sfondo : Tema.Riga;
            using (SolidBrush s = new SolidBrush(fondo)) e.Graphics.FillRectangle(s, r);
            if (e.Item.Selected && e.ColumnIndex == 0)
                using (SolidBrush s = new SolidBrush(Tema.Neon)) e.Graphics.FillRectangle(s, r.X, r.Y, 3, r.Height);
            Color c = e.Item.Selected ? Color.White : e.ColumnIndex == 0 ? e.Item.ForeColor : Tema.Tenue;
            Scrivi(e.Graphics, e.SubItem.Text, Font, r, c, Columns[e.ColumnIndex].TextAlign);
        }
    }
}
