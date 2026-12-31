namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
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

        static readonly string[] NomiPeriodi = { "Adesso", "Oggi", "7 giorni", "30 giorni" };
        static readonly string[] FrasiPeriodi = { null, "oggi", "negli ultimi 7 giorni", "negli ultimi 30 giorni" };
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
            try { intervalli = Intervalli.Leggi(Path.Combine(cartellaApp, "dati", "intervalli.txt")); }
            catch (IOException) { avviso = "Elenco delle aziende non trovato. "; }
            processi = new Processi();
            registro = new Registro(processi.Trova, intervalli);
            storico = new Storico(cartellaDati, inizio);
            registro.NomiNoti(storico.NomiRicordati(), true);

            float k;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            Text = "Cosa sta facendo il mio PC?";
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
            programmi.AccessibleName = "Programmi collegati a internet";
            siti.AccessibleName = "Destinazioni del programma scelto";

            testo.Multiline = true;
            testo.ReadOnly = true;
            testo.BorderStyle = BorderStyle.None;
            testo.BackColor = Tema.Sfondo;
            testo.ForeColor = Tema.Testo;
            testo.ScrollBars = ScrollBars.Vertical;
            testo.Font = Tema.Carattere(10.5f, FontStyle.Regular);
            testo.Dock = DockStyle.Fill;
            testo.AccessibleName = "Spiegazione";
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

            Controls.Add(divisione);
            Controls.Add(Comandi(k));
            Controls.Add(testata);
            Controls.Add(stato);

            notifica.Icon = Icon;
            notifica.Text = Text;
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

        Control Comandi(float k)
        {
            FlowLayoutPanel barra = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(50 * k), BackColor = Tema.Riga, Padding = new Padding((int)(12 * k), (int)(8 * k), 0, 0), WrapContents = false };
            for (int i = 0; i < NomiPeriodi.Length; i++)
            {
                int questo = i;
                RadioButton b = new RadioButton { Text = NomiPeriodi[i], Appearance = Appearance.Button, Checked = i == 0, TextAlign = ContentAlignment.MiddleCenter };
                b.CheckedChanged += delegate { if (b.Checked) { periodo = questo; Disegna(); } };
                b.FlatAppearance.CheckedBackColor = Tema.Scelta;
                barra.Controls.Add(Piatto(b, k, 104));
            }
            conserva.Text = "Conserva la cronologia";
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
            Button cancella = new Button { Text = "Cancella cronologia" };
            cancella.Click += delegate
            {
                if (MessageBox.Show(this, "Elimino tutta la cronologia salvata su questo PC? Non si può annullare.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { storico.Cancella(DateTime.Now); avvisoFile = ""; }
                catch (IOException ex) { avvisoFile = "Cronologia non cancellata: " + ex.Message + " "; }
                catch (UnauthorizedAccessException ex) { avvisoFile = "Cronologia non cancellata: " + ex.Message + " "; }
                Disegna();
            };
            barra.Controls.Add(Piatto(cancella, k, 178));
            return barra;
        }

        static ButtonBase Piatto(ButtonBase b, float k, int larghezza)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Tema.Bordo;
            b.FlatAppearance.MouseOverBackColor = Tema.Bordo;
            b.ForeColor = Tema.Neon;
            b.Size = new Size((int)(larghezza * k), (int)(33 * k));
            b.Margin = new Padding(0, 0, (int)(6 * k), 0);
            return b;
        }

        static void Colonne(ListView l, float k, params object[] v)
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
                catch (Win32Exception ex) { avviso += "Raccolta completa non riuscita: " + ex.Message + " "; }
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
            catch (Win32Exception ex) { avviso = "Lettura delle connessioni non riuscita: " + ex.Message + " "; }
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
                notifica.ShowBalloonTip(8000, mai.Count == 1 ? "Un programma nuovo si è collegato" : mai.Count + " programmi nuovi si sono collegati",
                    string.Join(", ", mai.Select(i => i.Nome).Take(4)) + ". È la prima volta che lo vedo: controlla se te lo aspetti.", ToolTipIcon.Info);
            if (giri % 60 == 0) Salva();

            // La VPN trasporta il traffico degli altri: si esclude per non contarlo due volte.
            long su = vivi.Where(p => !Spiegazioni.Vpn(p.Id)).Sum(p => p.Inviati), giu = vivi.Where(p => !Spiegazioni.Vpn(p.Id)).Sum(p => p.Ricevuti);
            double sec = Math.Max(0.5, (ora - ultimoGiro).TotalSeconds);
            if (giri > 1 && etw != null)
            {
                testata.Velocita = "↓ " + Spiegazioni.Dati((long)((giu - primaRicevuti) / sec)) + "/s  ↑ " + Spiegazioni.Dati((long)((su - primaInviati) / sec)) + "/s";
                testata.Campione((long)((su + giu - primaInviati - primaRicevuti) / sec));
            }
            else if (etw == null) testata.Velocita = "MODALITÀ LIMITATA";
            primaInviati = su; primaRicevuti = giu; ultimoGiro = ora;
            int attivi = vivi.Count(p => p.Ultima > ora.AddSeconds(-30));
            testata.Sotto = etw == null ? vivi.Count + " programmi collegati" : attivi == 1 ? "un programma attivo adesso" : attivi + " programmi attivi adesso";
            Disegna(vivi);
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
                p.Id.Chiave, (nuovi.Contains(p.Id.Chiave) ? "[NUOVO] " : "") + p.Id.Nome + (doppi.Contains(p.Id.Nome) ? " (" + p.Id.File + ")" : ""),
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
            stato.Text = errore + (etw == null ? "Senza permessi di amministratore non vedo le quantità di dati, i collegamenti brevi e parte dei nomi."
                : "Non leggo mai il contenuto del traffico. Nessun dato lascia questo PC."
                + (DateTime.Now - storico.Inizio < TimeSpan.FromDays(1) ? " Sto imparando i tuoi programmi: avvisi da domani." : ""));
        }

        string Quanti(long b) { return etw == null && (periodo == 0 || b == 0) ? "n/d" : Spiegazioni.Dati(b); }

        void MostraScelto()
        {
            Programma p = ultimi.FirstOrDefault(x => x.Id.Chiave == scelto);
            string t;
            if (p == null) t = periodo == 0 ? "Nessun programma si è ancora collegato." : "Nessun dato per questo periodo.";
            else
            {
                t = Spiegazioni.Descrivi(p, inizio, DateTime.Now, periodo == 0 ? etw != null : p.Inviati + p.Ricevuti > 0, FrasiPeriodi[periodo]);
                DateTime? prima = storico.PrimaVolta(p.Id.Chiave);
                if (prima != null) t += Environment.NewLine + "Visto la prima volta: " + prima.Value.ToString("dd/MM/yyyy HH:mm");
            }
            if (testo.Text != t) testo.Text = t;
            Riempi(siti, p == null ? new List<string[]>() : p.Destinazioni.Take(300).Select(d => new[]
                { d.Etichetta, d.Etichetta, d.Gestore ?? "", d.Connessioni.ToString(), Quanti(d.Inviati), Quanti(d.Ricevuti) }).ToList(), null);
        }

        // Aggiorna solo le celle cambiate, così l'elenco non sfarfalla e non perde la posizione.
        static void Riempi(ListView l, List<string[]> righe, string selezionata)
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

        public static void Avvia(string cartellaApp)
        {
            const string titolo = "Cosa sta facendo il mio PC?";
            Mutex m;
            bool prima;
            try { m = new Mutex(true, "CosaFaIlMioPc-aperta", out prima); }
            catch (UnauthorizedAccessException) { m = null; prima = false; } // aperta come amministratore
            if (!prima) MessageBox.Show("L'app è già aperta.", titolo);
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
