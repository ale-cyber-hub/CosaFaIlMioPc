// Le schede aggiuntive. Ogni scheda dice in alto cosa fa e se contatta internet.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    public abstract class Pagina : Panel
    {
        protected readonly float K;
        readonly List<Action> testi = new List<Action>();
        readonly List<Control> comandi = new List<Control>();
        protected bool Occupata;

        protected Pagina(float k)
        {
            K = k;
            Dock = DockStyle.Fill;
            BackColor = Tema.Sfondo;
            Visible = false;
        }

        /// <summary>Riscrive i testi fissi nella lingua attuale.</summary>
        public virtual void Testi() { foreach (Action a in testi) a(); }

        /// <summary>Chiamata ogni due secondi, anche quando la scheda non è visibile.</summary>
        public virtual void Battito(DateTime ora) { }

        protected void Bilingue(Control c, string it, string en)
        {
            Action a = delegate { c.Text = Lingua.T(it, en); };
            testi.Add(a);
            a();
        }

        protected ListaMatrix Tabella(string it, string en, params int[] larghezze)
        {
            ListaMatrix l = new ListaMatrix(K);
            foreach (int w in larghezze) l.Columns.Add("", (int)(w * K));
            Action a = delegate
            {
                string[] t = Lingua.T(it, en).Split('|');
                for (int i = 0; i < t.Length; i++) l.Columns[i].Text = t[i];
                l.AccessibleName = t[0];
            };
            testi.Add(a);
            a();
            return l;
        }

        protected void Componi(Control pieno, params Control[] sopra)
        {
            Controls.Add(pieno);
            for (int i = sopra.Length - 1; i >= 0; i--) Controls.Add(sopra[i]);
        }

        protected Label Nota(string it, string en)
        {
            Label l = new Label { Dock = DockStyle.Top, Height = (int)(58 * K), Padding = new Padding((int)(16 * K), 0, (int)(16 * K), 0), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Tema.Tenue };
            Bilingue(l, it, en);
            return l;
        }

        protected Label Riga(Color colore, int altezza)
        {
            return new Label { Dock = DockStyle.Top, Height = (int)(altezza * K), Padding = new Padding((int)(16 * K), 0, (int)(16 * K), 0), TextAlign = ContentAlignment.MiddleLeft, ForeColor = colore, AutoEllipsis = true };
        }

        protected FlowLayoutPanel Barra(params Control[] c)
        {
            FlowLayoutPanel p = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(48 * K), Padding = new Padding((int)(14 * K), (int)(6 * K), 0, 0), WrapContents = false, BackColor = Tema.Riga };
            p.Controls.AddRange(c);
            return p;
        }

        protected Button Pulsante(string it, string en, int larghezza, Action fai)
        {
            Button b = new Button();
            Finestra.Piatto(b, K, larghezza);
            Bilingue(b, it, en);
            b.Click += delegate { fai(); };
            comandi.Add(b);
            return b;
        }

        protected TextBox Campo(int larghezza, string it, string en)
        {
            TextBox t = new TextBox { Width = (int)(larghezza * K), BackColor = Tema.Sfondo, ForeColor = Tema.Testo, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, (int)(4 * K), (int)(8 * K), 0) };
            testi.Add(delegate { t.AccessibleName = Lingua.T(it, en); });
            t.AccessibleName = Lingua.T(it, en);
            return t;
        }

        protected static void Invio(TextBox t, Action fai)
        {
            t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; fai(); } };
        }

        protected TextBox Esito()
        {
            TextBox t = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Tema.Sfondo, ForeColor = Tema.Testo, Dock = DockStyle.Fill };
            testi.Add(delegate { t.AccessibleName = Lingua.T("Risultato", "Result"); });
            t.HandleCreated += delegate { Tema.BarreScure(t); };
            return t;
        }

        protected Panel Bordo(Control c)
        {
            Panel p = new Panel { Dock = DockStyle.Fill, Padding = new Padding((int)(16 * K), (int)(12 * K), (int)(8 * K), (int)(8 * K)) };
            p.Controls.Add(c);
            return p;
        }

        protected static string Messaggio(Exception e)
        {
            WebException w = e as WebException;
            if (w != null || e is System.Net.Sockets.SocketException) return Lingua.T("Non sono riuscito a collegarmi: ", "I couldn't connect: ") + e.Message;
            return e.Message;
        }

        /// <summary>Lavora in un altro filo e torna qui per mostrare l'esito. L'interfaccia non si blocca.</summary>
        protected void Lavora<T>(Func<T> lavoro, Action<T> fine, Action<string> errore)
        {
            if (Occupata) return;
            Occupata = true;
            foreach (Control c in comandi) c.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                T r = default(T);
                string male = null;
                try { r = lavoro(); }
                catch (Exception e) { male = Messaggio(e); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        Occupata = false;
                        foreach (Control c in comandi) c.Enabled = true;
                        if (male != null) errore(male);
                        else
                        {
                            try { fine(r); }
                            catch (IOException e) { errore(e.Message); }
                            catch (UnauthorizedAccessException e) { errore(e.Message); }
                        }
                    });
                }
                catch (InvalidOperationException) { } // finestra chiusa nel frattempo
            });
        }

        protected static void Colora(ListView l, Func<object, Color> colore)
        {
            foreach (ListViewItem v in l.Items) { Color c = colore(v.Tag); if (v.ForeColor != c) v.ForeColor = c; }
        }
    }

    public class PaginaDispositivi : Pagina
    {
        readonly ArchivioDispositivi archivio;
        readonly Produttori produttori;
        readonly Action<string, string> notifica;
        readonly ListaMatrix lista;
        readonly Label stato;
        readonly CheckBox auto = new CheckBox();
        readonly TextBox nome;
        string rete;
        DateTime ultima = DateTime.MinValue;
        bool imposto;

        public PaginaDispositivi(float k, string cartella, Produttori produttori, Action<string, string> notifica) : base(k)
        {
            archivio = new ArchivioDispositivi(cartella);
            this.produttori = produttori;
            this.notifica = notifica;
            lista = Tabella("Dispositivo|Azienda|Indirizzo|MAC|Visto", "Device|Company|Address|MAC|Seen", 250, 270, 130, 160, 120);
            stato = Riga(Tema.Testo, 32);
            nome = Campo(190, "Nome da dare al dispositivo", "Name for the device");
            auto.AutoSize = true;
            auto.Margin = new Padding((int)(14 * k), (int)(6 * k), (int)(14 * k), 0);
            Bilingue(auto, "Ogni 10 minuti", "Every 10 minutes");
            auto.Checked = archivio.Controllata != null;
            auto.CheckedChanged += delegate { CambiaAuto(); };
            Invio(nome, Rinomina);
            Componi(lista, Nota("Chi è collegato alla tua rete. Cerco solo nella rete locale: nulla esce verso internet. Usalo sulla tua rete, non su quelle altrui.",
                "Who is connected to your network. I only search the local network: nothing goes out to the internet. Use it on your own network, not other people's."),
                Barra(Pulsante("Cerca adesso", "Search now", 130, delegate { Cerca(false); }), auto, nome, Pulsante("Dai questo nome", "Use this name", 150, Rinomina), Pulsante("Dimentica tutti", "Forget all", 150, Dimentica)), stato);
        }

        void CambiaAuto()
        {
            if (imposto) return;
            if (auto.Checked && rete == null) { Cerca(true); return; } // prima serve sapere qual è la rete
            Scegli(auto.Checked);
        }

        void Scegli(bool si)
        {
            try { archivio.Controllata = si ? rete : null; }
            catch (IOException e) { stato.Text = e.Message; }
            catch (UnauthorizedAccessException e) { stato.Text = e.Message; }
        }

        void Cerca(bool poiControlla)
        {
            ultima = DateTime.Now;
            stato.Text = Lingua.T("Sto cercando, servono alcuni secondi...", "Searching, this takes a few seconds...");
            Lavora(delegate
            {
                Lan lan = ScansioneLan.Trova();
                return lan == null ? null : Tuple.Create(lan.MacGateway, ScansioneLan.Cerca(lan, produttori));
            }, delegate(Tuple<string, List<Dispositivo>> r)
            {
                if (r == null)
                {
                    stato.Text = Lingua.T("Non trovo una rete di casa: controlla di essere collegato al Wi-Fi o al cavo.", "I can't find a home network: check that you're connected to Wi-Fi or a cable.");
                    if (poiControlla) { imposto = true; auto.Checked = false; imposto = false; }
                    return;
                }
                rete = r.Item1;
                if (poiControlla) Scegli(true);
                Avvisa(archivio.Unisci(rete, r.Item2, DateTime.Now));
                Mostra();
            }, delegate(string e) { stato.Text = e; });
        }

        void Avvisa(List<Dispositivo> nuovi)
        {
            if (nuovi.Count == 0) return;
            notifica(nuovi.Count == 1 ? Lingua.T("Un dispositivo nuovo è nella tua rete", "A new device is on your network") : nuovi.Count + Lingua.T(" dispositivi nuovi nella tua rete", " new devices on your network"),
                string.Join(", ", nuovi.Select(Etichetta).Take(4)));
        }

        static string Azienda(Dispositivo d) { return d.Produttore == "*" ? Lingua.T("nascosta (tipico dei telefoni)", "hidden (typical of phones)") : d.Produttore; }

        static string Etichetta(Dispositivo d)
        {
            string n = d.NomeScelto != "" ? d.NomeScelto : d.Nome != "" ? d.Nome : Lingua.T("Senza nome", "No name") + " (" + d.Indirizzo + ")";
            return n + (d.Questo ? Lingua.T(" - questo PC", " - this PC") : d.Router ? " - router" : "");
        }

        void Mostra()
        {
            if (rete == null) return;
            List<Dispositivo> l = archivio.Elenco(rete);
            Finestra.Riempi(lista, l.Select(d => new[] { d.Mac, (d.Nuovo ? Lingua.T("[NUOVO] ", "[NEW] ") : "") + Etichetta(d), Azienda(d), d.Indirizzo, d.Mac,
                d.Presente ? Lingua.T("adesso", "now") : d.Ultima.ToString("d MMM, HH:mm", Lingua.Cultura) }).ToList(), null);
            HashSet<string> nuovi = new HashSet<string>(l.Where(d => d.Nuovo).Select(d => d.Mac)), via = new HashSet<string>(l.Where(d => !d.Presente).Select(d => d.Mac));
            Colora(lista, t => nuovi.Contains((string)t) ? Tema.Ambra : via.Contains((string)t) ? Tema.Tenue : Tema.Testo);
            stato.Text = l.Count(d => d.Presente) + Lingua.T(" dispositivi collegati alle ", " devices connected at ") + ultima.ToString("HH:mm") + Lingua.T(". Chi è in standby può non rispondere.", ". Sleeping devices may not answer.");
        }

        void Rinomina()
        {
            if (rete == null || lista.SelectedItems.Count == 0) { stato.Text = Lingua.T("Scegli prima un dispositivo dall'elenco.", "Choose a device from the list first."); return; }
            string mac = (string)lista.SelectedItems[0].Tag;
            archivio.Elenco(rete).First(d => d.Mac == mac).NomeScelto = nome.Text.Trim();
            try { archivio.Salva(); }
            catch (IOException e) { stato.Text = e.Message; return; }
            catch (UnauthorizedAccessException e) { stato.Text = e.Message; return; }
            nome.Clear();
            Mostra();
        }

        void Dimentica()
        {
            if (MessageBox.Show(this, Lingua.T("Dimentico tutti i dispositivi e i nomi che hai dato? Non si può annullare.", "Forget all devices and the names you gave them? This cannot be undone."), Finestra.Titolo,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { archivio.Dimentica(); }
            catch (IOException e) { stato.Text = e.Message; return; }
            catch (UnauthorizedAccessException e) { stato.Text = e.Message; return; }
            lista.Items.Clear();
            stato.Text = "";
        }

        public override void Battito(DateTime ora)
        {
            if (!auto.Checked || Occupata || ora - ultima < TimeSpan.FromMinutes(10)) return;
            string scelta = archivio.Controllata;
            if (scelta == null) return;
            ultima = ora;
            Lavora(delegate
            {
                // Su una rete diversa da quella scelta non si cerca nulla.
                Lan lan = ScansioneLan.Trova();
                return lan == null || lan.MacGateway != scelta ? null : ScansioneLan.Cerca(lan, produttori);
            }, delegate(List<Dispositivo> r)
            {
                if (r == null) return;
                rete = scelta;
                Avvisa(archivio.Unisci(rete, r, DateTime.Now));
                Mostra();
            }, delegate(string e) { stato.Text = e; });
        }

        public override void Testi() { base.Testi(); Mostra(); }
    }

    public class PaginaPorte : Pagina
    {
        readonly Func<int, Identita> identifica;
        readonly ListaMatrix lista;
        readonly Label stato;
        readonly TextBox indirizzo;
        List<PortaAperta> porte = new List<PortaAperta>();
        string controllato; // null = questo PC

        public PaginaPorte(float k, Func<int, Identita> identifica) : base(k)
        {
            this.identifica = identifica;
            lista = Tabella("Cosa è|Programma|Porta|Chi può raggiungerla", "What it is|Program|Port|Who can reach it", 400, 250, 70, 270);
            stato = Riga(Tema.Testo, 32);
            indirizzo = Campo(170, "Indirizzo del dispositivo", "Device address");
            Invio(indirizzo, Dispositivo);
            Componi(lista, Nota("Le porte sono ingressi per chi si collega da fuori. Controlla solo dispositivi tuoi: accetto solo indirizzi della rete locale e provo 30 porte comuni.",
                "Ports are entrances for incoming connections. Only check devices you own: I accept local network addresses only and try 30 common ports."),
                Barra(Pulsante("Questo PC", "This PC", 120, QuestoPc), Pulsante("Il router", "The router", 120, Router), indirizzo, Pulsante("Controlla indirizzo", "Check address", 180, Dispositivo)), stato);
        }

        void QuestoPc()
        {
            Lavora(delegate { return Porte.QuestoPc(identifica); }, delegate(List<PortaAperta> r) { controllato = null; porte = r; Mostra(); }, delegate(string e) { stato.Text = e; });
        }

        void Router() { Controlla(delegate { Lan l = ScansioneLan.Trova(); if (l == null) throw new InvalidOperationException(Lingua.T("Non trovo il router.", "I can't find the router.")); return l.Gateway; }); }

        void Dispositivo()
        {
            IPAddress ip;
            if (!IPAddress.TryParse(indirizzo.Text.Trim(), out ip) || !Porte.Consentito(ip))
            {
                stato.Text = Lingua.T("Scrivi un indirizzo della tua rete, per esempio 192.168.1.20.", "Enter an address on your network, such as 192.168.1.20.");
                return;
            }
            Controlla(delegate { return ip; });
        }

        void Controlla(Func<IPAddress> quale)
        {
            stato.Text = Lingua.T("Sto controllando...", "Checking...");
            Lavora(delegate { IPAddress ip = quale(); return Tuple.Create(ip.ToString(), Porte.Controlla(ip)); },
                delegate(Tuple<string, List<PortaAperta>> r) { controllato = r.Item1; porte = r.Item2; Mostra(); }, delegate(string e) { stato.Text = e; });
        }

        void Mostra()
        {
            Finestra.Riempi(lista, porte.Select(p => new[] { p.Numero + "|" + p.SoloQuestoPc, Porte.Spiega(p.Numero), Lingua.Mostra(p.Programma), p.Numero.ToString(),
                p.SoloQuestoPc ? Lingua.T("solo questo PC", "this PC only") : controllato == null ? Lingua.T("la rete, se il firewall vuole", "the network, if firewall allows") : Lingua.T("la rete locale", "the local network") }).ToList(), null);
            Colora(lista, t => { string[] v = ((string)t).Split('|'); return v[1] == "True" ? Tema.Tenue : Porte.DaControllare(int.Parse(v[0])) ? Tema.Ambra : Tema.Testo; });
            stato.Text = controllato == null ? porte.Count(p => !p.SoloQuestoPc) + Lingua.T(" porte aperte verso la rete, ", " ports open to the network, ") + porte.Count(p => p.SoloQuestoPc) + Lingua.T(" solo interne. In ambra quelle da valutare.", " internal only. Amber ones deserve a look.")
                : porte.Count == 0 ? controllato + Lingua.T(": nessuna delle porte comuni risponde, oppure il dispositivo è spento.", ": none of the common ports answer, or the device is off.")
                : controllato + ": " + porte.Count + Lingua.T(" porte aperte nella rete locale. Non significa che siano raggiungibili da internet.", " ports open on the local network. This doesn't mean they can be reached from the internet.");
        }

        public override void Testi() { base.Testi(); if (porte.Count > 0) Mostra(); }
    }

    public class PaginaLink : Pagina
    {
        readonly TextBox link, esito;

        public PaginaLink(float k) : base(k)
        {
            link = Campo(430, "Link da controllare", "Link to check");
            esito = Esito();
            Invio(link, Leggi);
            Componi(Bordo(esito), Nota("«Leggi» esamina il link senza collegarsi. «Segui» contatta il sito: chi lo gestisce può vedere il tuo indirizzo IP e sapere che il link è stato aperto.",
                "\"Read\" examines the link without connecting. \"Follow\" contacts the site: its owner can see your IP address and know the link was opened."),
                Barra(link, Pulsante("Leggi", "Read", 90, Leggi), Pulsante("Segui (internet)", "Follow (internet)", 170, Segui), Pulsante("Scegli un file...", "Choose a file...", 170, ScegliFile)));
        }

        bool Valido(out Uri u)
        {
            u = null;
            try { u = Link.Leggi(link.Text); return true; }
            catch (FormatException e) { esito.Text = e.Message; return false; }
        }

        static string Descrivi(Uri u)
        {
            List<string> i = Link.Indizi(u);
            return Lingua.T("Sito: ", "Site: ") + u.DnsSafeHost + Environment.NewLine + Environment.NewLine + (i.Count == 0 ? Lingua.T("Nessun indizio sospetto nell'indirizzo. Non basta per dire che è sicuro.", "Nothing suspicious in the address. That alone doesn't mean it is safe.")
                : string.Join(Environment.NewLine, i.Select(x => "! " + x)));
        }

        void Leggi() { Uri u; if (Valido(out u)) esito.Text = Descrivi(u); }

        void Segui()
        {
            Uri u;
            if (!Valido(out u)) return;
            esito.Text = Lingua.T("Sto seguendo il link...", "Following the link...");
            Lavora(delegate { string nota; List<PassoLink> p = Link.Segui(u, out nota); return Tuple.Create(p, nota); }, delegate(Tuple<List<PassoLink>, string> r)
            {
                StringBuilder s = new StringBuilder();
                for (int i = 0; i < r.Item1.Count; i++) s.AppendLine((i + 1) + ". " + r.Item1[i].Url.AbsoluteUri + (r.Item1[i].Codice == 0 ? "" : "  [" + r.Item1[i].Codice + "]"));
                Uri fine = r.Item1[r.Item1.Count - 1].Url;
                s.AppendLine().AppendLine(Lingua.T("ARRIVA A", "IT LEADS TO")).AppendLine(Descrivi(fine));
                if (r.Item2 != null) s.AppendLine().AppendLine("! " + r.Item2);
                s.AppendLine().Append(Lingua.T("La pagina non è stata aperta: se usa uno script per spostarti altrove, da qui non si vede.", "The page was not opened: if it uses a script to send you elsewhere, it doesn't show here."));
                esito.Text = s.ToString();
            }, delegate(string e) { esito.Text = e; });
        }

        void ScegliFile()
        {
            string f;
            using (OpenFileDialog d = new OpenFileDialog { DereferenceLinks = false })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                f = d.FileName;
            }
            Esamina(f);
        }

        public void Esamina(string f)
        {
            esito.Text = Lingua.T("Sto leggendo il file...", "Reading the file...");
            Lavora(delegate { return ControlloFile.Esamina(f); }, delegate(EsameFile r)
            {
                string firma = r.Firma == 0 ? Lingua.T("valida, di ", "valid, by ") + r.Firmatario : r.Firma == 2 ? Lingua.T("NON VALIDA o di un ente non riconosciuto. Non aprirlo se non sai da dove viene.", "INVALID or from an unrecognized authority. Don't open it if you don't know where it came from.")
                    : Lingua.T("assente. È normale per foto e documenti; per un programma è un motivo di prudenza.", "none. Normal for photos and documents; for a program, a reason for caution.");
                esito.Text = Path.GetFileName(f) + Environment.NewLine + Environment.NewLine + Lingua.T("Contenuto: ", "Content: ") + r.Tipo + ", " + Spiegazioni.Dati(r.Dimensione) + Environment.NewLine + Lingua.T("Firma: ", "Signature: ") + firma + Environment.NewLine
                    + string.Concat(r.Avvisi.Select(a => Environment.NewLine + "! " + a + Environment.NewLine)) + Environment.NewLine + "SHA-256  " + r.Sha256 + Environment.NewLine + "SHA-1    " + r.Sha1 + Environment.NewLine + "MD5      " + r.Md5 + Environment.NewLine + Environment.NewLine
                    + Lingua.T("Puoi confrontare SHA-256 con quello pubblicato dall'autore. Il file non è stato inviato a nessuno. Non è un controllo antivirus.", "You can compare SHA-256 with the one published by the author. The file was not sent anywhere. This is not an antivirus scan.");
            }, delegate(string e) { esito.Text = e; });
        }
    }

    public class PaginaPassword : Pagina
    {
        readonly TextBox password, esito;

        public PaginaPassword(float k) : base(k)
        {
            password = Campo(330, "Password da verificare", "Password to check");
            password.UseSystemPasswordChar = true;
            esito = Esito();
            Invio(password, Verifica);
            Componi(Bordo(esito), Nota("Chiede a Have I Been Pwned se la password è in una violazione nota. Invia solo i primi 5 caratteri della sua impronta: la password non lascia il PC.",
                "Asks Have I Been Pwned whether the password is in a known breach. It sends only the first 5 characters of its hash: the password never leaves the PC."),
                Barra(password, Pulsante("Verifica (internet)", "Check (internet)", 190, Verifica)));
        }

        void Verifica()
        {
            string p = password.Text;
            if (p == "") return;
            password.Clear();
            esito.Text = Lingua.T("Sto verificando...", "Checking...");
            Lavora(delegate { return PasswordViolate.Cerca(p); }, delegate(long n)
            {
                esito.ForeColor = n > 0 ? Tema.Ambra : Tema.Testo;
                esito.Text = n > 0 ? Lingua.T("COMPROMESSA: compare ", "COMPROMISED: it appears ") + n.ToString("N0", Lingua.Cultura) + Lingua.T(" volte nelle violazioni note.", " times in known breaches.") + Environment.NewLine + Environment.NewLine
                        + Lingua.T("Cambiala ovunque la usi, con una diversa per ogni sito. Puoi crearne una nella scheda Strumenti.", "Change it everywhere you use it, with a different one for each site. You can create one in the Tools tab.")
                    : Lingua.T("Non trovata nelle violazioni note.", "Not found in known breaches.") + Environment.NewLine + Environment.NewLine
                        + Lingua.T("È un buon segno, ma non garantisce che sia robusta: evita parole comuni e non riutilizzarla.", "That's a good sign, but it doesn't guarantee it is strong: avoid common words and don't reuse it.");
            }, delegate(string e) { esito.ForeColor = Tema.Testo; esito.Text = e; });
        }
    }

    public class PaginaMetadati : Pagina
    {
        readonly TextBox esito;
        readonly Button pulisci;
        string file;

        public PaginaMetadati(float k) : base(k)
        {
            esito = Esito();
            pulisci = Pulsante("Crea copia pulita", "Create clean copy", 180, Pulisci);
            Componi(Bordo(esito), Nota("Mostra e toglie i dati nascosti da foto JPEG e PNG e da documenti Word, Excel e PowerPoint. L'originale resta com'è. Tutto avviene sul PC.",
                "Shows and removes hidden data from JPEG and PNG photos and Word, Excel and PowerPoint documents. The original stays as it is. Everything happens on this PC."),
                Barra(Pulsante("Scegli un file...", "Choose a file...", 170, Scegli), pulisci));
        }

        void Scegli()
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = Metadati.Filtro })
                if (d.ShowDialog(this) == DialogResult.OK) Apri(d.FileName);
        }

        public void Apri(string f)
        {
            file = null;
            Lavora(delegate { return Metadati.Leggi(f); }, delegate(List<string> r)
            {
                file = f;
                esito.Text = Path.GetFileName(f) + Environment.NewLine + Environment.NewLine + (r.Count == 0 ? Lingua.T("Non ho trovato dati nascosti conosciuti.", "I found no known hidden data.") : string.Join(Environment.NewLine, r.Select(x => "- " + x)));
            }, delegate(string e) { esito.Text = e; });
        }

        void Pulisci()
        {
            if (file == null) { esito.Text = Lingua.T("Scegli prima un file.", "Choose a file first."); return; }
            string f = file;
            Lavora(delegate { string n = Metadati.Pulisci(f); return Tuple.Create(n, Metadati.Leggi(n)); }, delegate(Tuple<string, List<string>> r)
            {
                esito.Text = Lingua.T("Copia creata: ", "Copy created: ") + r.Item1 + Environment.NewLine + Environment.NewLine + (r.Item2.Count == 0 ? Lingua.T("Ho ricontrollato la copia: non contiene più dati nascosti conosciuti.", "I checked the copy again: it no longer contains known hidden data.")
                        : Lingua.T("Nella copia resta:", "Still in the copy:") + Environment.NewLine + string.Join(Environment.NewLine, r.Item2.Select(x => "- " + x)))
                    + Environment.NewLine + Environment.NewLine + Lingua.T("Ciò che si vede nella foto o si legge nel testo resta, per esempio una targa o un nome.", "What is visible in the photo or written in the text stays, such as a number plate or a name.");
            }, delegate(string e) { esito.Text = e; });
        }
    }

    public class PaginaAvvio : Pagina
    {
        readonly ArchivioAvvii archivio;
        readonly Action<string, string> notifica;
        readonly ListaMatrix lista;
        readonly Label stato;
        readonly CheckBox windows = new CheckBox();
        List<Avvio> avvii = new List<Avvio>();
        DateTime ultima = DateTime.MinValue;
        bool incompleto;

        public PaginaAvvio(float k, string cartella, Action<string, string> notifica) : base(k)
        {
            archivio = new ArchivioAvvii(cartella);
            this.notifica = notifica;
            lista = Tabella("Nome|Azienda|Da dove parte|Stato|Comando", "Name|Company|Starts from|State|Command", 330, 190, 180, 70, 280);
            stato = Riga(Tema.Testo, 32);
            windows.AutoSize = true;
            windows.Margin = new Padding((int)(14 * k), (int)(6 * k), 0, 0);
            Bilingue(windows, "Mostra anche Microsoft", "Show Microsoft too");
            windows.CheckedChanged += delegate { Mostra(); };
            Componi(lista, Nota("Cosa parte da solo con Windows. Ricontrollo ogni 30 minuti e ti avviso se compare qualcosa. Qui si guarda soltanto: per spegnere un'app usa le impostazioni di Windows.",
                "What starts by itself with Windows. I check again every 30 minutes and alert you if something appears. This is view only: to turn an app off, use Windows settings."),
                Barra(Pulsante("Ricontrolla", "Check again", 130, Controlla), Pulsante("Impostazioni di Windows", "Windows settings", 220, delegate { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); }), windows), stato);
        }

        void Controlla()
        {
            ultima = DateTime.Now;
            Lavora(delegate { bool i; List<Avvio> r = LettoreAvvii.Leggi(out i); return Tuple.Create(r, i); }, delegate(Tuple<List<Avvio>, bool> r)
            {
                avvii = r.Item1;
                incompleto = r.Item2;
                List<Avvio> nuovi = archivio.Confronta(avvii);
                if (nuovi.Count > 0)
                    notifica(nuovi.Count == 1 ? Lingua.T("Un programma nuovo parte con Windows", "A new program starts with Windows") : nuovi.Count + Lingua.T(" programmi nuovi partono con Windows", " new programs start with Windows"),
                        string.Join(", ", nuovi.Select(a => a.Nome).Take(4)));
                Mostra();
            }, delegate(string e) { stato.Text = e; });
        }

        // L'azienda è quella dichiarata dal file: un elemento nuovo si mostra sempre.
        void Mostra()
        {
            List<Avvio> v = avvii.Where(a => windows.Checked || a.Nuovo || !(a.Azienda.StartsWith("Microsoft", StringComparison.Ordinal) || a.Comando.StartsWith("(", StringComparison.Ordinal))).OrderByDescending(a => a.Nuovo).ToList();
            Finestra.Riempi(lista, v.Select(a => new[] { a.Chiave, (a.Nuovo ? Lingua.T("[NUOVO] ", "[NEW] ") : "") + a.Nome, a.Azienda == "" ? Lingua.T("non dichiarata", "not stated") : a.Azienda,
                LettoreAvvii.NomeOrigine(a.Origine), a.Spento ? Lingua.T("spento", "off") : Lingua.T("attivo", "on"), a.Comando }).ToList(), null);
            HashSet<string> nuovi = new HashSet<string>(v.Where(a => a.Nuovo).Select(a => a.Chiave)), spenti = new HashSet<string>(v.Where(a => a.Spento).Select(a => a.Chiave));
            Colora(lista, t => nuovi.Contains((string)t) ? Tema.Ambra : spenti.Contains((string)t) ? Tema.Tenue : Tema.Testo);
            stato.Text = v.Count + Lingua.T(" elementi mostrati su ", " items shown of ") + avvii.Count + "." + (incompleto ? Lingua.T(" Una parte non è leggibile senza permessi di amministratore.", " Some can't be read without administrator rights.") : "");
        }

        public override void Battito(DateTime ora) { if (!Occupata && ora - ultima > TimeSpan.FromMinutes(30)) Controlla(); }
        public override void Testi() { base.Testi(); if (avvii.Count > 0) Mostra(); }
    }

    public class PaginaStrumenti : Pagina
    {
        readonly TextBox ingresso, uscita;

        public PaginaStrumenti(float k) : base(k)
        {
            ingresso = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle, BackColor = Tema.Riga, ForeColor = Tema.Testo, Dock = DockStyle.Fill, MaxLength = 0 };
            ingresso.HandleCreated += delegate { Tema.BarreScure(ingresso); };
            uscita = Esito();
            Panel alto = new Panel { Dock = DockStyle.Top, Height = (int)(140 * k), Padding = new Padding((int)(16 * k), (int)(10 * k), (int)(16 * k), (int)(6 * k)) };
            alto.Controls.Add(ingresso);
            Componi(Bordo(uscita), Nota("Scrivi o incolla qui sotto e scegli cosa fare. Lavora tutto sul PC, tranne DNS che chiede il nome al tuo servizio DNS.",
                "Type or paste below and choose what to do. Everything runs on this PC, except DNS, which asks your DNS service for the name."), alto,
                Barra(Strumento("In Base64", "To Base64", 110, Strumenti.InBase64), Strumento("Da Base64", "From Base64", 120, Strumenti.DaBase64), Strumento("Hash", "Hash", 70, Strumenti.Hash), Strumento("JSON", "JSON", 70, Strumenti.FormattaJson),
                    Strumento("JWT", "JWT", 64, Strumenti.Jwt), Strumento("DNS (rete)", "DNS (network)", 126, Strumenti.Dns), Pulsante("Password", "Password", 100, delegate { uscita.Text = Strumenti.Password(20); }),
                    Pulsante("Copia", "Copy", 80, Copia)));
        }

        Button Strumento(string it, string en, int larghezza, Func<string, string> f)
        {
            return Pulsante(it, en, larghezza, delegate
            {
                string t = ingresso.Text;
                Lavora(delegate { return f(t); }, delegate(string r) { uscita.Text = r; }, delegate(string e) { uscita.Text = e; });
            });
        }

        void Copia()
        {
            if (uscita.Text == "") return;
            try { Clipboard.SetText(uscita.Text); }
            catch (System.Runtime.InteropServices.ExternalException) { } // appunti occupati da un altro programma: si riprova
        }

        public override void Testi() { base.Testi(); if (ingresso != null) ingresso.AccessibleName = Lingua.T("Testo", "Text"); }
    }
}
