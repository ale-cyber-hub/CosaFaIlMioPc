namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Security.Principal;
    using System.Threading;
    using System.Windows.Forms;

    public class Finestra : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct UltimoInput { public int Dimensione; public uint Tempo; }
        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref UltimoInput u);

        static string[] NomiPeriodi() { return Lingua.T("Adesso|Oggi|7 giorni|30 giorni", "Now|Today|7 days|30 days").Split('|'); }
        static string FrasePeriodo(int i) { return i == 0 ? null : Lingua.T("|oggi|negli ultimi 7 giorni|negli ultimi 30 giorni", "|today|in the last 7 days|in the last 30 days").Split('|')[i]; }
        public static string Titolo { get { return Lingua.T("Cosa sta facendo il mio PC?", "What is my PC doing?"); } }
        static readonly int[] Giorni = { 0, 1, 7, 30 };

        readonly Registro registro;
        readonly Processi processi;
        readonly Storico storico;
        readonly DateTime inizio = DateTime.Now;
        readonly Testata testata;
        readonly ListaMatrix programmi, siti;
        readonly TextBox testo = new TextBox();
        readonly Label stato = new Label();
        readonly CheckBox conserva = new CheckBox();
        readonly Button cancella = new Button(), cambiaLingua = new Button();
        readonly List<RadioButton> periodi = new List<RadioButton>(), schede = new List<RadioButton>();
        readonly List<Pagina> pagine = new List<Pagina>();
        readonly Panel traffico = new Panel { Dock = DockStyle.Fill };
        readonly NotifyIcon notifica = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly HashSet<string> nuovi = new HashSet<string>();
        SessioneEtw etw;
        volatile bool inattivo;
        string scelto, avviso = "", avvisoFile = "";
        bool aggiornando;
        int letturaNomi, giri, periodo;
        long primaInviati, primaRicevuti;
        DateTime ultimoGiro;
        List<Programma> ultimi = new List<Programma>();

        public Finestra(string cartellaApp, string cartellaDati)
        {
            Tema.Prepara();
            Intervalli intervalli = new Intervalli();
            try { intervalli = Intervalli.Leggi(cartellaApp == null ? null : Path.Combine(cartellaApp, "dati", "intervalli.txt")); }
            catch (IOException) { avviso = Lingua.T("Elenco delle aziende non trovato. ", "Company list not found. "); }
            processi = new Processi();
            registro = new Registro(processi.Trova, intervalli);
            storico = new Storico(cartellaDati, inizio);
            registro.NomiNoti(storico.NomiRicordati(), true);
            string lingua = storico.LinguaScelta;
            if (lingua != null) Lingua.Inglese = lingua == "en";

            float k;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            Icon = Tema.Icona();
            Font = Tema.Carattere(10f, FontStyle.Regular);
            BackColor = Tema.Sfondo;
            ForeColor = Tema.Testo;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)(1180 * k), (int)(740 * k));
            MinimumSize = new Size((int)(940 * k), (int)(560 * k));

            testata = new Testata(k);
            programmi = new ListaMatrix(k);
            siti = new ListaMatrix(k);
            Colonne(programmi, k, "Programma", 235, "Collegam.", 92, "Inviati", 88, "Ricevuti", 92);
            Colonne(siti, k, "Si collega a", 220, "Azienda", 150, "Volte", 64, "Inviati", 88, "Ricevuti", 92);

            testo.Multiline = true;
            testo.ReadOnly = true;
            testo.BorderStyle = BorderStyle.None;
            testo.BackColor = Tema.Sfondo;
            testo.ForeColor = Tema.Testo;
            testo.ScrollBars = ScrollBars.Vertical;
            testo.Font = Tema.Carattere(10.5f, FontStyle.Regular);
            testo.Dock = DockStyle.Fill;
            testo.HandleCreated += delegate { Tema.BarreScure(testo); };

            Panel riquadro = new Panel { Dock = DockStyle.Top, Height = (int)(250 * k), Padding = new Padding((int)(16 * k)) };
            riquadro.Controls.Add(testo);
            SplitContainer divisione = new SplitContainer { Dock = DockStyle.Fill, Size = ClientSize, BackColor = Tema.Bordo, SplitterWidth = 2 };
            divisione.Panel1.BackColor = divisione.Panel2.BackColor = Tema.Sfondo;
            divisione.SplitterDistance = (int)(540 * k);
            divisione.Panel1.Controls.Add(programmi);
            divisione.Panel2.Controls.Add(siti);
            divisione.Panel2.Controls.Add(riquadro);

            stato.Dock = DockStyle.Bottom;
            stato.Height = (int)(44 * k);
            stato.Padding = new Padding((int)(14 * k), 0, (int)(14 * k), 0);
            stato.BackColor = Tema.Riga;
            stato.ForeColor = Tema.Tenue;
            stato.TextAlign = ContentAlignment.MiddleLeft;
            stato.AutoEllipsis = true;

            traffico.Controls.Add(divisione);
            traffico.Controls.Add(Comandi(k));
            Panel centro = new Panel { Dock = DockStyle.Fill };
            centro.Controls.Add(traffico);
            pagine.Add(new PaginaDispositivi(k, cartellaDati, new Produttori(Dati.Apri(cartellaApp, "produttori.txt")), Avvisa));
            pagine.Add(new PaginaPorte(k, processi.Trova));
            pagine.Add(new PaginaLink(k));
            pagine.Add(new PaginaPassword(k));
            pagine.Add(new PaginaMetadati(k));
            pagine.Add(new PaginaAvvio(k, cartellaDati, Avvisa));
            pagine.Add(new PaginaStrumenti(k));
            foreach (Pagina p in pagine) centro.Controls.Add(p);
            Controls.Add(centro);
            Controls.Add(Navigazione(k));
            Controls.Add(testata);
            Controls.Add(stato);

            notifica.Icon = Icon;
            Testi();
            notifica.Visible = true;
            notifica.BalloonTipClicked += delegate { Mostra(); };
            notifica.MouseClick += delegate { Mostra(); };

            programmi.SelectedIndexChanged += delegate
            {
                if (aggiornando || programmi.SelectedItems.Count == 0) return;
                scelto = (string)programmi.SelectedItems[0].Tag;
                MostraScelto();
            };
            timer.Interval = 2000;
            timer.Tick += delegate { Aggiorna(); };
            Load += delegate { Tema.BarraTitolo(this); };
            Shown += delegate { Inizia(); };
            FormClosed += delegate
            {
                timer.Stop();
                if (etw != null) etw.Dispose();
                registro.Versa(storico, DateTime.Now);
                Salva();
                notifica.Dispose();
            };
        }

        Control Navigazione(float k)
        {
            FlowLayoutPanel barra = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(44 * k), BackColor = Tema.Sfondo, Padding = new Padding((int)(12 * k), (int)(6 * k), 0, 0), WrapContents = false };
            for (int i = 0; i <= pagine.Count; i++)
            {
                int questa = i;
                RadioButton b = new RadioButton { Appearance = Appearance.Button, Checked = i == 0, TextAlign = ContentAlignment.MiddleCenter };
                b.CheckedChanged += delegate { if (b.Checked) Vai(questa); };
                b.FlatAppearance.CheckedBackColor = Tema.Scelta;
                schede.Add(b);
                Piatto(b, k, new[] { 84, 108, 66, 108, 92, 92, 70, 98 }[i]);
                b.FlatAppearance.BorderSize = 0;
                barra.Controls.Add(b);
            }
            cambiaLingua.Click += delegate { CambiaLingua(); };
            barra.Controls.Add(Piatto(cambiaLingua, k, 88));
            return barra;
        }

        void Vai(int scheda)
        {
            traffico.Visible = scheda == 0;
            for (int i = 0; i < pagine.Count; i++) pagine[i].Visible = i == scheda - 1;
        }

        void Avvisa(string titolo, string testo) { notifica.ShowBalloonTip(8000, titolo, testo, ToolTipIcon.Info); }

        void Testi()
        {
            string[] s = Lingua.T("Traffico|Dispositivi|Porte|Link e file|Password|Metadati|Avvio|Strumenti", "Traffic|Devices|Ports|Links, files|Password|Metadata|Startup|Tools").Split('|');
            for (int i = 0; i < schede.Count; i++) schede[i].Text = s[i];
            foreach (Pagina p in pagine) p.Testi();
            Text = notifica.Text = Titolo;
            string[] nomi = NomiPeriodi();
            for (int i = 0; i < periodi.Count; i++) periodi[i].Text = nomi[i];
            conserva.Text = Lingua.T("Conserva la cronologia", "Keep history");
            cancella.Text = Lingua.T("Cancella cronologia", "Delete history");
            cambiaLingua.Text = Lingua.T("English", "Italiano");
            string[] a = Lingua.T("Programma|Collegam.|Inviati|Ricevuti", "Program|Connect.|Sent|Received").Split('|');
            string[] b = Lingua.T("Si collega a|Azienda|Volte|Inviati|Ricevuti", "Connects to|Company|Times|Sent|Received").Split('|');
            for (int i = 0; i < a.Length; i++) programmi.Columns[i].Text = a[i];
            for (int i = 0; i < b.Length; i++) siti.Columns[i].Text = b[i];
            programmi.AccessibleName = Lingua.T("Programmi collegati a internet", "Programs connected to the internet");
            siti.AccessibleName = Lingua.T("Destinazioni del programma scelto", "Destinations of the selected program");
            testo.AccessibleName = Lingua.T("Spiegazione", "Explanation");
        }

        void CambiaLingua()
        {
            Lingua.Inglese = !Lingua.Inglese;
            try { storico.LinguaScelta = Lingua.Inglese ? "en" : "it"; }
            catch (IOException) { }                 // vale comunque fino alla chiusura
            catch (UnauthorizedAccessException) { }
            Testi();
            Sottotitolo(registro.Copia());
            Disegna();
        }

        Control Comandi(float k)
        {
            FlowLayoutPanel barra = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(50 * k), BackColor = Tema.Riga, Padding = new Padding((int)(12 * k), (int)(8 * k), 0, 0), WrapContents = false };
            for (int i = 0; i < Giorni.Length; i++)
            {
                int questo = i;
                RadioButton b = new RadioButton { Appearance = Appearance.Button, Checked = i == 0, TextAlign = ContentAlignment.MiddleCenter };
                b.CheckedChanged += delegate { if (b.Checked) { periodo = questo; Disegna(); } };
                b.FlatAppearance.CheckedBackColor = Tema.Scelta;
                periodi.Add(b);
                barra.Controls.Add(Piatto(b, k, 104));
            }
            conserva.Checked = storico.Conserva;
            conserva.AutoSize = true;
            conserva.Margin = new Padding((int)(26 * k), (int)(6 * k), (int)(14 * k), 0);
            conserva.CheckedChanged += delegate
            {
                try { storico.Conserva = conserva.Checked; }
                catch (IOException ex) { avvisoFile = "Scelta non salvata: " + ex.Message + " "; }
                catch (UnauthorizedAccessException ex) { avvisoFile = "Scelta non salvata: " + ex.Message + " "; }
            };
            barra.Controls.Add(conserva);
            cancella.Click += delegate
            {
                if (MessageBox.Show(this, Lingua.T("Elimino tutta la cronologia salvata su questo PC? Non si può annullare.", "Delete all history saved on this PC? This cannot be undone."), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { storico.Cancella(DateTime.Now); avvisoFile = ""; }
                catch (IOException ex) { avvisoFile = "Cronologia non cancellata: " + ex.Message + " "; }
                catch (UnauthorizedAccessException ex) { avvisoFile = "Cronologia non cancellata: " + ex.Message + " "; }
                Disegna();
            };
            barra.Controls.Add(Piatto(cancella, k, 178));
            return barra;
        }

        internal static ButtonBase Piatto(ButtonBase b, float k, int larghezza)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Tema.Bordo;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 36, 16);
            b.ForeColor = Tema.Neon;
            b.Size = new Size((int)(larghezza * k), (int)(33 * k));
            b.Margin = new Padding(0, 0, (int)(6 * k), 0);
            return b;
        }

        internal static void Colonne(ListView l, float k, params object[] v)
        {
            for (int i = 0; i < v.Length; i += 2)
                l.Columns.Add((string)v[i], (int)((int)v[i + 1] * k), i == 0 || (string)v[i] == "Azienda" ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        }

        void Mostra()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void Inizia()
        {
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                try
                {
                    etw = new SessioneEtw(
                        delegate(EventoRete e) { registro.Rete(e, DateTime.Now, inattivo, false); },
                        registro.Dns, processi.Avviato);
                }
                catch (Win32Exception ex) { avviso += Lingua.T("Raccolta completa non riuscita: ", "Full monitoring failed: ") + ex.Message + " "; }
            }
            LeggiNomi();
            Fotografa(); // connessioni già aperte prima dell'avvio
            Aggiorna();
            timer.Start();
        }

        void LeggiNomi() // in un altro filo: può richiedere qualche istante
        {
            if (Interlocked.Exchange(ref letturaNomi, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { registro.NomiNoti(MemoriaDns.Leggi(), false); }
                catch (Exception) { } // i nomi sono un aiuto in più: senza, si mostra l'indirizzo
                finally { Interlocked.Exchange(ref letturaNomi, 0); }
            });
        }

        void Fotografa()
        {
            try { foreach (EventoRete e in TabellaTcp.Leggi()) registro.Rete(e, DateTime.Now, false, true); }
            catch (Win32Exception ex) { avviso = Lingua.T("Lettura delle connessioni non riuscita: ", "Could not read connections: ") + ex.Message + " "; }
        }

        void Salva()
        {
            if (!conserva.Checked) return;
            try { storico.Salva(); avvisoFile = ""; }
            catch (IOException ex) { avvisoFile = "Cronologia non salvata: " + ex.Message + " "; }
            catch (UnauthorizedAccessException ex) { avvisoFile = "Cronologia non salvata: " + ex.Message + " "; }
        }

        void Aggiorna()
        {
            UltimoInput u = new UltimoInput { Dimensione = 8 };
            if (GetLastInputInfo(ref u)) inattivo = unchecked((uint)Environment.TickCount - u.Tempo) > 10 * 60 * 1000;
            if (etw == null) Fotografa();
            giri++;
            if (giri % 5 == 0) LeggiNomi();

            DateTime ora = DateTime.Now;
            List<Programma> vivi = registro.Copia();
            List<Identita> mai = registro.Versa(storico, ora);
            foreach (Identita id in mai) nuovi.Add(id.Chiave);
            if (mai.Count > 0)
                Avvisa(mai.Count == 1 ? Lingua.T("Un programma nuovo si è collegato", "A new program connected") : mai.Count + Lingua.T(" programmi nuovi si sono collegati", " new programs connected"),
                    string.Join(", ", mai.Select(i => Lingua.Mostra(i.Nome)).Take(4)) + Lingua.T(". È la prima volta che lo vedo: controlla se te lo aspetti.", ". I haven't seen it before: check whether you expect it."));
            if (giri % 60 == 0) Salva();
            foreach (Pagina p in pagine) p.Battito(ora);

            // La VPN trasporta il traffico degli altri: si esclude per non contarlo due volte.
            long su = vivi.Where(p => !Spiegazioni.Vpn(p.Id)).Sum(p => p.Inviati), giu = vivi.Where(p => !Spiegazioni.Vpn(p.Id)).Sum(p => p.Ricevuti);
            double sec = Math.Max(0.5, (ora - ultimoGiro).TotalSeconds);
            if (giri > 1 && etw != null)
            {
                testata.Velocita = "↓ " + Spiegazioni.Dati((long)((giu - primaRicevuti) / sec)) + "/s  ↑ " + Spiegazioni.Dati((long)((su - primaInviati) / sec)) + "/s";
                testata.Campione((long)((su + giu - primaInviati - primaRicevuti) / sec));
            }
            primaInviati = su; primaRicevuti = giu; ultimoGiro = ora;
            Sottotitolo(vivi);
            Disegna(vivi);
        }

        void Sottotitolo(List<Programma> vivi)
        {
            if (etw == null) testata.Velocita = Lingua.T("MODALITÀ LIMITATA", "LIMITED MODE");
            DateTime limite = DateTime.Now.AddSeconds(-30);
            int n = etw == null ? vivi.Count : vivi.Count(p => p.Ultima > limite);
            testata.Sotto = n == 1 ? Lingua.T("un programma", "one program") : n + Lingua.T(" programmi", " programs");
            testata.Sotto += etw == null ? (n == 1 ? Lingua.T(" collegato", " connected") : Lingua.T(" collegati", " connected"))
                : n == 1 ? Lingua.T(" attivo adesso", " active now") : Lingua.T(" attivi adesso", " active now");
        }

        void Disegna() { Disegna(registro.Copia()); }

        void Disegna(List<Programma> vivi)
        {
            ultimi = periodo == 0 ? vivi : storico.Periodo(DateTime.Now, Giorni[periodo]);
            if (!ultimi.Any(p => p.Id.Chiave == scelto)) scelto = ultimi.Count > 0 ? ultimi[0].Id.Chiave : null;
            HashSet<string> doppi = new HashSet<string>(ultimi.GroupBy(p => p.Id.Nome).Where(g => g.Count() > 1).Select(g => g.Key));
            aggiornando = true;
            Riempi(programmi, ultimi.Select(p => new[]
            {
                p.Id.Chiave, (nuovi.Contains(p.Id.Chiave) ? Lingua.T("[NUOVO] ", "[NEW] ") : "") + Lingua.Mostra(p.Id.Nome) + (doppi.Contains(p.Id.Nome) ? " (" + p.Id.File + ")" : ""),
                p.Connessioni.ToString(), Quanti(p.Inviati), Quanti(p.Ricevuti)
            }).ToList(), scelto);
            aggiornando = false;
            foreach (ListViewItem v in programmi.Items)
            {
                Color c = nuovi.Contains((string)v.Tag) ? Tema.Ambra : Tema.Testo;
                if (v.ForeColor != c) v.ForeColor = c;
            }
            MostraScelto();

            string errore = avviso + avvisoFile + (etw != null && etw.UltimoErrore != null ? etw.UltimoErrore + " " : "");
            stato.ForeColor = errore == "" ? Tema.Tenue : Tema.Ambra;
            stato.Text = errore + (etw == null ? Lingua.T("Senza permessi di amministratore non vedo le quantità di dati, i collegamenti brevi e parte dei nomi.",
                    "Without administrator rights I can't see data amounts, brief connections and some names.")
                : Lingua.T("Non leggo mai il contenuto del traffico. Contatto internet solo dai pulsanti che lo dicono.", "I never read traffic content. I only use the internet from buttons that say so.")
                + (DateTime.Now - storico.Inizio < TimeSpan.FromDays(1) ? Lingua.T(" Sto imparando i tuoi programmi: avvisi da domani.", " Learning your programs: alerts start tomorrow.") : ""));
        }

        string Quanti(long b) { return etw == null && (periodo == 0 || b == 0) ? "n/d" : Spiegazioni.Dati(b); }

        void MostraScelto()
        {
            Programma p = ultimi.FirstOrDefault(x => x.Id.Chiave == scelto);
            string t;
            if (p == null) t = periodo == 0 ? Lingua.T("Nessun programma si è ancora collegato.", "No program has connected yet.") : Lingua.T("Nessun dato per questo periodo.", "No data for this period.");
            else
            {
                t = Spiegazioni.Descrivi(p, inizio, DateTime.Now, periodo == 0 ? etw != null : p.Inviati + p.Ricevuti > 0, FrasePeriodo(periodo));
                DateTime? prima = storico.PrimaVolta(p.Id.Chiave);
                if (prima != null) t += Environment.NewLine + Lingua.T("Visto la prima volta: ", "First seen: ") + prima.Value.ToString("d MMM yyyy, HH:mm", Lingua.Cultura);
            }
            if (testo.Text != t) testo.Text = t;
            Riempi(siti, p == null ? new List<string[]>() : p.Destinazioni.Take(300).Select(d => new[]
                { d.Etichetta, d.Etichetta, Lingua.Mostra(d.Gestore) ?? "", d.Connessioni.ToString(), Quanti(d.Inviati), Quanti(d.Ricevuti) }).ToList(), null);
        }

        // Aggiorna solo le celle cambiate, così l'elenco non sfarfalla e non perde la posizione.
        internal static void Riempi(ListView l, List<string[]> righe, string selezionata)
        {
            l.BeginUpdate();
            while (l.Items.Count > righe.Count) l.Items.RemoveAt(l.Items.Count - 1);
            for (int i = 0; i < righe.Count; i++)
            {
                string[] r = righe[i];
                if (i == l.Items.Count) l.Items.Add(new ListViewItem(r.Skip(1).ToArray()));
                ListViewItem v = l.Items[i];
                v.Tag = r[0];
                for (int c = 1; c < r.Length; c++) if (v.SubItems[c - 1].Text != r[c]) v.SubItems[c - 1].Text = r[c];
                if (selezionata != null && v.Selected != (r[0] == selezionata)) v.Selected = r[0] == selezionata;
            }
            l.EndUpdate();
        }
    }

    public static class Applicazione
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        /// <summary>Ingresso dell'exe portatile. Con --limited non chiede i permessi di amministratore.</summary>
        [STAThread]
        public static void Main(string[] argomenti)
        {
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            if (!admin && !argomenti.Contains("--limited"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true });
                    return;
                }
                catch (Win32Exception) { } // permesso rifiutato: si continua in modalità limitata
            }
            Avvia(null);
        }

        /// <param name="cartellaApp">Cartella dei sorgenti, oppure null se si usa l'exe.</param>
        public static void Avvia(string cartellaApp)
        {
            Mutex m;
            bool prima;
            try { m = new Mutex(true, "CosaFaIlMioPc-aperta", out prima); }
            catch (UnauthorizedAccessException) { m = null; prima = false; } // aperta come amministratore
            if (!prima) MessageBox.Show(Lingua.T("L'app è già aperta.", "The app is already open."), Finestra.Titolo);
            else
            {
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.Run(new Finestra(cartellaApp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CosaFaIlMioPc")));
            }
            if (m != null) m.Dispose();
        }
    }
}
