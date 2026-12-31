// Conteggi per programma e frasi in linguaggio semplice. Tutto resta in memoria: nulla è salvato o inviato.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.RegularExpressions;

    public class Identita
    {
        public string Chiave, Nome, File, Percorso;
    }

    public class Destinazione
    {
        public string Nome;        // nome del sito, oppure null se sconosciuto
        public string Indirizzo;
        public string Gestore;     // azienda, solo se il dominio è nell'elenco
        public bool Locale;
        public long Inviati, Ricevuti;
        public int Connessioni;
        public int GiaConnessioni;            // parte già passata alla cronologia
        public long GiaInviati, GiaRicevuti;
        public DateTime Ultima;
        public List<DateTime> Orari = new List<DateTime>();

        public string Etichetta
        {
            get
            {
                if (Locale) return Lingua.T("Rete locale (", "Local network (") + Indirizzo + ")";
                return Nome ?? Lingua.T("Nome sconosciuto (", "Unknown name (") + Indirizzo + ")";
            }
        }
    }

    public class Programma
    {
        public Identita Id;
        public long Inviati, Ricevuti, InviatiDaInattivo;
        public int Connessioni;
        public DateTime Ultima;
        public List<Destinazione> Destinazioni = new List<Destinazione>();
    }

    public class Registro
    {
        const int MaxOrari = 200;
        readonly object blocco = new object();
        readonly Func<int, Identita> identifica;
        readonly Dictionary<string, Programma> programmi = new Dictionary<string, Programma>();
        readonly Dictionary<string, Dictionary<IPAddress, Destinazione>> destinazioni = new Dictionary<string, Dictionary<IPAddress, Destinazione>>();
        readonly Dictionary<string, DateTime> flussi = new Dictionary<string, DateTime>();
        readonly Dictionary<IPAddress, string> nomi = new Dictionary<IPAddress, string>();
        readonly Dictionary<string, string> nomiPerProgramma = new Dictionary<string, string>();

        readonly HashSet<IPAddress> nomiVecchi = new HashSet<IPAddress>(); // arrivano dalla cronologia, non da oggi
        readonly Intervalli intervalli;

        public Registro(Func<int, Identita> identifica, Intervalli intervalli)
        {
            this.identifica = identifica;
            this.intervalli = intervalli;
        }

        void Assegna(Destinazione d, IPAddress ip, string nome)
        {
            d.Nome = nome;
            if (!d.Locale) d.Gestore = Spiegazioni.Gestore(nome) ?? intervalli.Trova(ip);
        }

        /// <summary>Passa alla cronologia solo ciò che è successo dall'ultima volta. Restituisce i programmi mai visti.</summary>
        public List<Identita> Versa(Storico s, DateTime ora)
        {
            List<Identita> nuovi = new List<Identita>();
            lock (blocco)
                foreach (Programma p in programmi.Values)
                    foreach (KeyValuePair<IPAddress, Destinazione> v in destinazioni[p.Id.Chiave])
                    {
                        Destinazione d = v.Value;
                        int c = d.Connessioni - d.GiaConnessioni;
                        long i = d.Inviati - d.GiaInviati, r = d.Ricevuti - d.GiaRicevuti;
                        if (c == 0 && i == 0 && r == 0) continue;
                        d.GiaConnessioni = d.Connessioni; d.GiaInviati = d.Inviati; d.GiaRicevuti = d.Ricevuti;
                        if (s.Aggiungi(ora, p.Id, d, c, i, r, !nomiVecchi.Contains(v.Key))) nuovi.Add(p.Id);
                    }
            return nuovi;
        }

        public void Dns(int pid, EventoDns e)
        {
            Identita id = identifica(pid);
            lock (blocco)
            {
                if (nomi.Count > 20000) { nomi.Clear(); nomiPerProgramma.Clear(); }
                foreach (IPAddress ip in e.Indirizzi)
                {
                    nomi[ip] = e.Nome;
                    nomiVecchi.Remove(ip);
                    nomiPerProgramma[id.Chiave + "|" + ip] = e.Nome;
                }
            }
        }

        public void NomiNoti(List<EventoDns> voci, bool daCronologia)
        {
            lock (blocco)
                foreach (EventoDns e in voci)
                    foreach (IPAddress ip in e.Indirizzi)
                    {
                        if (nomi.ContainsKey(ip) && (daCronologia || !nomiVecchi.Contains(ip))) continue;
                        nomi[ip] = e.Nome;
                        if (daCronologia) nomiVecchi.Add(ip); else nomiVecchi.Remove(ip);
                    }
        }

        /// <param name="soloNuovi">true per le fotografie ripetute: una connessione già vista non si riconta.</param>
        public void Rete(EventoRete e, DateTime ora, bool inattivo, bool soloNuovi)
        {
            Identita id = identifica(e.Pid);
            lock (blocco)
            {
                Programma p;
                if (!programmi.TryGetValue(id.Chiave, out p))
                {
                    programmi[id.Chiave] = p = new Programma { Id = id };
                    destinazioni[id.Chiave] = new Dictionary<IPAddress, Destinazione>();
                }
                Destinazione d;
                if (!destinazioni[id.Chiave].TryGetValue(e.Remoto, out d))
                {
                    d = new Destinazione { Indirizzo = e.Remoto.ToString(), Locale = ReteLocale(e.Remoto) };
                    string nome;
                    if (!nomiPerProgramma.TryGetValue(id.Chiave + "|" + e.Remoto, out nome)) nomi.TryGetValue(e.Remoto, out nome);
                    Assegna(d, e.Remoto, nome);
                    destinazioni[id.Chiave][e.Remoto] = d;
                    p.Destinazioni.Add(d);
                }

                string flusso = (e.Udp ? "u" : "t") + e.Pid + "|" + e.PortaLocale + "|" + e.Remoto + "|" + e.PortaRemota;
                bool gia = flussi.ContainsKey(flusso);
                flussi[flusso] = ora;
                if (!gia || (e.Tipo == TipoEvento.Connessione && !soloNuovi))
                {
                    p.Connessioni++;
                    d.Connessioni++;
                    d.Orari.Add(ora);
                    if (d.Orari.Count > MaxOrari) d.Orari.RemoveAt(0);
                }
                if (flussi.Count > 50000)
                    foreach (string k in flussi.Where(f => f.Value < ora.AddMinutes(-10)).Select(f => f.Key).ToList()) flussi.Remove(k);

                if (e.Tipo == TipoEvento.Inviati)
                {
                    p.Inviati += e.Byte;
                    d.Inviati += e.Byte;
                    if (inattivo && !d.Locale) p.InviatiDaInattivo += e.Byte;
                }
                else if (e.Tipo == TipoEvento.Ricevuti) { p.Ricevuti += e.Byte; d.Ricevuti += e.Byte; }
                p.Ultima = d.Ultima = ora;
            }
        }

        /// <summary>Copia sicura per l'interfaccia; gli indirizzi dello stesso sito sono uniti.</summary>
        public List<Programma> Copia()
        {
            lock (blocco)
            {
                // Il nome può arrivare dopo il collegamento.
                foreach (Dictionary<IPAddress, Destinazione> gruppo in destinazioni.Values)
                    foreach (KeyValuePair<IPAddress, Destinazione> v in gruppo)
                    {
                        string nome;
                        if (v.Value.Nome != null || !nomi.TryGetValue(v.Key, out nome)) continue;
                        Assegna(v.Value, v.Key, nome);
                    }
                return programmi.Values.Select(p => new Programma
                {
                    Id = p.Id, Inviati = p.Inviati, Ricevuti = p.Ricevuti, InviatiDaInattivo = p.InviatiDaInattivo,
                    Connessioni = p.Connessioni, Ultima = p.Ultima,
                    Destinazioni = p.Destinazioni.GroupBy(d => d.Etichetta).Select(g => new Destinazione
                    {
                        Nome = g.First().Nome, Indirizzo = g.First().Indirizzo, Gestore = g.First().Gestore, Locale = g.First().Locale,
                        Inviati = g.Sum(d => d.Inviati), Ricevuti = g.Sum(d => d.Ricevuti), Connessioni = g.Sum(d => d.Connessioni),
                        Ultima = g.Max(d => d.Ultima), Orari = g.SelectMany(d => d.Orari).OrderBy(t => t).ToList()
                    }).OrderByDescending(d => d.Inviati + d.Ricevuti).ThenByDescending(d => d.Connessioni).ToList()
                }).OrderByDescending(p => p.Inviati + p.Ricevuti).ThenByDescending(p => p.Connessioni).ThenBy(p => p.Id.Nome).ToList();
            }
        }

        public static bool ReteLocale(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            if (b.Length == 4)
                return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168)
                    || (b[0] == 169 && b[1] == 254) || b[0] >= 224;
            return (b[0] & 0xFE) == 0xFC || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) || b[0] == 0xFF;
        }
    }

    public class Processi
    {
        class Voce { public Identita Id; public string Avviato; public DateTime Letta; }
        readonly Dictionary<int, Voce> cache = new Dictionary<int, Voce>();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int QueryDosDeviceW(string unita, StringBuilder percorso, int massimo);
        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(int accesso, bool eredita, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageNameW(IntPtr h, int formato, StringBuilder nome, ref int lunghezza);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        /// <summary>Un nuovo processo è partito: il percorso si ricorda, il resto si legge solo se va in rete.</summary>
        public void Avviato(int pid, string percorso)
        {
            lock (cache) cache[pid] = new Voce { Avviato = percorso };
        }

        // Da \Device\HarddiskVolume3\... a C:\...
        static string PercorsoNormale(string p)
        {
            foreach (DriveInfo u in DriveInfo.GetDrives())
            {
                StringBuilder s = new StringBuilder(512);
                string lettera = u.Name.TrimEnd('\\');
                if (QueryDosDeviceW(lettera, s, s.Capacity) != 0 && p.StartsWith(s + "\\", StringComparison.OrdinalIgnoreCase))
                    return lettera + p.Substring(s.Length);
            }
            return p;
        }

        public Identita Trova(int pid)
        {
            lock (cache)
            {
                Voce v;
                bool presente = cache.TryGetValue(pid, out v);
                // Windows riusa i numeri dei processi: ogni tanto si ricontrolla.
                if (presente && v.Id != null && (DateTime.UtcNow - v.Letta).TotalSeconds < 20) return v.Id;
                Identita id = presente && v.Id == null ? DaPercorso(PercorsoNormale(v.Avviato)) : Leggi(pid);
                if (id == null)
                    id = presente ? v.Id : new Identita { Chiave = "?", Nome = "Programmi non identificati", File = "" };
                cache[pid] = new Voce { Id = id, Letta = DateTime.UtcNow };
                return id;
            }
        }

        static Identita Leggi(int pid)
        {
            if (pid == 0 || pid == 4) return new Identita { Chiave = "sistema", Nome = "Windows (sistema)", File = "System" };
            string percorso = null;
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h != IntPtr.Zero)
            {
                StringBuilder s = new StringBuilder(2048);
                int n = s.Capacity;
                if (QueryFullProcessImageNameW(h, 0, s, ref n)) percorso = s.ToString();
                CloseHandle(h);
            }
            if (percorso == null)
            {
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                        return new Identita { Chiave = p.ProcessName.ToLowerInvariant(), Nome = p.ProcessName == "svchost" ? "Servizi di Windows" : p.ProcessName, File = p.ProcessName + ".exe" };
                }
                catch (ArgumentException) { return null; }
                catch (InvalidOperationException) { return null; }
            }
            return DaPercorso(percorso);
        }

        /// <summary>Senza numeri di versione: un aggiornamento non deve sembrare un programma nuovo.</summary>
        public static string ChiaveStabile(string percorso)
        {
            return Regex.Replace(percorso.ToLowerInvariant(), @"\d+(\.\d+)+", "*");
        }

        static Identita DaPercorso(string percorso)
        {
            string file = Path.GetFileName(percorso), nome = null;
            if (file.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) nome = "Servizi di Windows";
            else
            {
                try { nome = FileVersionInfo.GetVersionInfo(percorso).FileDescription; }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
            }
            if (string.IsNullOrWhiteSpace(nome)) nome = Path.GetFileNameWithoutExtension(file);
            return new Identita { Chiave = ChiaveStabile(percorso), Nome = nome.Trim(), File = file, Percorso = percorso };
        }
    }

    public static class Spiegazioni
    {
        const long MB = 1024 * 1024;
        static CultureInfo It { get { return Lingua.Cultura; } }

        // Elenco volutamente corto: meglio nessun nome che un nome sbagliato.
        static readonly string[,] Gestori =
        {
            { "google.com", "Google" }, { "googleapis.com", "Google" }, { "gstatic.com", "Google" }, { "googlevideo.com", "Google (YouTube)" },
            { "youtube.com", "Google (YouTube)" }, { "ytimg.com", "Google (YouTube)" }, { "gvt1.com", "Google" }, { "gvt2.com", "Google" },
            { "doubleclick.net", "Google (pubblicità)" }, { "google-analytics.com", "Google (statistiche)" },
            { "microsoft.com", "Microsoft" }, { "windowsupdate.com", "Microsoft (aggiornamenti)" }, { "windows.com", "Microsoft" },
            { "office.com", "Microsoft" }, { "office.net", "Microsoft" }, { "live.com", "Microsoft" }, { "msftconnecttest.com", "Microsoft (prova di connessione)" },
            { "bing.com", "Microsoft" }, { "msn.com", "Microsoft" }, { "skype.com", "Microsoft" }, { "azureedge.net", "Microsoft (rete di distribuzione)" },
            { "github.com", "GitHub (Microsoft)" }, { "githubusercontent.com", "GitHub (Microsoft)" },
            { "mozilla.org", "Mozilla" }, { "mozilla.com", "Mozilla" }, { "mozilla.net", "Mozilla" },
            { "spotify.com", "Spotify" }, { "scdn.co", "Spotify" }, { "anthropic.com", "Anthropic" }, { "claude.ai", "Anthropic" },
            { "facebook.com", "Meta" }, { "fbcdn.net", "Meta" }, { "whatsapp.net", "Meta (WhatsApp)" }, { "whatsapp.com", "Meta (WhatsApp)" }, { "instagram.com", "Meta" },
            { "steampowered.com", "Valve (Steam)" }, { "steamcontent.com", "Valve (Steam)" }, { "steamserver.net", "Valve (Steam)" },
            { "discord.com", "Discord" }, { "discord.gg", "Discord" }, { "dropbox.com", "Dropbox" }, { "apple.com", "Apple" }, { "icloud.com", "Apple" },
            { "amazonaws.com", "Amazon (ospita servizi di altri)" }, { "cloudfront.net", "Amazon (ospita servizi di altri)" },
            { "akamaiedge.net", "Akamai (ospita servizi di altri)" }, { "akamai.net", "Akamai (ospita servizi di altri)" },
            { "cloudflare.com", "Cloudflare" }, { "wikipedia.org", "Wikimedia" }, { "telegram.org", "Telegram" }
        };

        static readonly HashSet<string> Browser = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "librewolf.exe" };

        public static string Gestore(string nome)
        {
            if (nome == null) return null;
            for (int i = 0; i < Gestori.GetLength(0); i++)
                if (nome == Gestori[i, 0] || nome.EndsWith("." + Gestori[i, 0], StringComparison.Ordinal)) return Gestori[i, 1];
            return null;
        }

        public static bool Vpn(Identita id)
        {
            string f = id.File ?? "";
            return f.IndexOf("vpn", StringComparison.OrdinalIgnoreCase) >= 0 || f.StartsWith("wireguard", StringComparison.OrdinalIgnoreCase);
        }

        public static string Dati(long b)
        {
            if (b < 1024) return b + Lingua.T(" byte", " bytes");
            if (b < MB) return (b / 1024.0).ToString("0", It) + " KB";
            if (b < 1024 * MB) return (b / (double)MB).ToString("0.0", It) + " MB";
            return (b / (1024.0 * MB)).ToString("0.00", It) + " GB";
        }

        static string Collegamenti(int n) { return n == 1 ? Lingua.T("un collegamento", "one connection") : n + Lingua.T(" collegamenti", " connections"); }

        static string Durata(double secondi)
        {
            if (secondi < 90) return Math.Round(secondi) + Lingua.T(" secondi", " seconds");
            return Math.Round(secondi / 60) + Lingua.T(" minuti", " minutes");
        }

        /// <summary>Intervallo medio in secondi se i collegamenti sono regolari, altrimenti 0.</summary>
        public static double Regolarita(List<DateTime> orari)
        {
            // Collegamenti quasi contemporanei contano come uno solo.
            List<DateTime> t = new List<DateTime>();
            foreach (DateTime o in orari) if (t.Count == 0 || (o - t[t.Count - 1]).TotalSeconds > 2) t.Add(o);
            if (t.Count < 7) return 0;
            List<double> d = new List<double>();
            for (int i = 1; i < t.Count; i++) d.Add((t[i] - t[i - 1]).TotalSeconds);
            double media = d.Average();
            double scarto = Math.Sqrt(d.Average(x => (x - media) * (x - media)));
            return media >= 10 && scarto / media < 0.15 ? media : 0;
        }

        public static string Descrivi(Programma p, DateTime inizio, DateTime ora, bool completa, string periodo)
        {
            StringBuilder s = new StringBuilder();
            string nome = Lingua.Mostra(p.Id.Nome);
            bool oltreOra = (ora - inizio).TotalMinutes >= 60;
            int recenti = p.Destinazioni.Sum(d => d.Orari.Count(t => t > ora.AddHours(-1)));
            if (periodo == null && oltreOra && recenti == 0) s.Append(nome + Lingua.T(" non ha aperto nuovi collegamenti nell'ultima ora.", " has not opened new connections in the last hour."));
            else
            {
                s.Append(nome + Lingua.T(" ha usato ", " used ") + Collegamenti(periodo == null && oltreOra ? recenti : p.Connessioni));
                s.Append(periodo != null ? " " + periodo : oltreOra ? Lingua.T(" nell'ultima ora", " in the last hour") : Lingua.T(" da quando hai aperto questa finestra", " since you opened this window"));
                Destinazione prima = p.Destinazioni.FirstOrDefault(d => !d.Locale) ?? p.Destinazioni.FirstOrDefault();
                if (prima != null)
                {
                    string verso = prima.Locale ? Lingua.T("dispositivi della tua rete", "devices on your network") : prima.Nome != null ? (Lingua.Mostra(Gestore(prima.Nome)) ?? prima.Nome)
                        : prima.Gestore != null ? Lingua.T("un server di ", "a server run by ") + Lingua.Mostra(prima.Gestore) : Lingua.T("un server di cui non conosco il nome", "a server whose name I don't know");
                    s.Append((p.Destinazioni.Count > 1 ? Lingua.T(", soprattutto verso ", ", mostly to ") : Lingua.T(" verso ", " to ")) + verso);
                }
                s.Append(".");
            }
            if (completa) s.Append(Lingua.T(" In tutto ha inviato ", " In total it sent ") + Dati(p.Inviati) + Lingua.T(" e ricevuto ", " and received ") + Dati(p.Ricevuti) + ".");
            s.AppendLine().AppendLine();

            if (Browser.Contains(p.Id.File ?? "")) s.AppendLine(Lingua.T("È un browser: è normale che contatti molti siti, anche diversi da quelli che visiti, perché le pagine caricano immagini, pubblicità e statistiche da altri server.",
                "This is a browser. It normally contacts many sites, including ones you didn't visit, because pages load images, ads and analytics from other servers."));
            else if (Vpn(p.Id))
                s.AppendLine(Lingua.T("Sembra una VPN: fa passare il traffico degli altri programmi, quindi gli stessi dati possono comparire due volte, qui e nel programma che li usa.",
                    "This looks like a VPN. It carries traffic for other programs, so the same data can appear twice: here and in the program using it."));
            else if (p.Id.Nome == "Servizi di Windows" || p.Id.Chiave == "sistema") s.AppendLine(Lingua.T("Fa parte di Windows, che si collega per aggiornamenti, orario e altre funzioni. Più servizi sono riuniti in questa voce.",
                "This is part of Windows, which connects for updates, time and other features. Several services are grouped here."));
            else if (p.Id.Chiave == "?") s.AppendLine(Lingua.T("Erano già chiusi quando ho provato a riconoscerli.", "They had already closed when I tried to identify them."));
            else s.AppendLine(Lingua.T("Non ho abbastanza elementi per dire se è il comportamento abituale di questo programma.",
                "I don't have enough information to say whether this is usual for this program."));

            foreach (string o in Osservazioni(p)) s.AppendLine().AppendLine(Lingua.T("Da notare: ", "Worth noting: ") + o);
            if (p.Id.Percorso != null) s.AppendLine().Append("File: " + p.Id.Percorso);
            return s.ToString().TrimEnd();
        }

        public static List<string> Osservazioni(Programma p)
        {
            List<string> r = new List<string>();
            if (p.InviatiDaInattivo > 50 * MB)
                r.Add(Lingua.T("ha inviato ", "it sent ") + Dati(p.InviatiDaInattivo) + Lingua.T(" mentre non usavi mouse e tastiera. Può essere un backup o una sincronizzazione: controlla se te lo aspetti.",
                    " while you weren't using the mouse or keyboard. It may be a backup or a sync: check whether you expect it."));
            long inviati = p.Destinazioni.Where(d => !d.Locale).Sum(d => d.Inviati), ricevuti = p.Destinazioni.Where(d => !d.Locale).Sum(d => d.Ricevuti);
            if (inviati > 50 * MB && inviati > 3 * ricevuti)
                r.Add(Lingua.T("ha inviato molti più dati di quanti ne abbia ricevuti. È normale se carica file, fa backup o videochiamate.",
                    "it sent much more data than it received. That is normal for file uploads, backups and video calls."));
            foreach (Destinazione d in p.Destinazioni.Where(d => !d.Locale))
            {
                double ogni = Regolarita(d.Orari);
                if (ogni > 0)
                {
                    r.Add(Lingua.T("si collega a ", "it connects to ") + d.Etichetta + Lingua.T(" a intervalli regolari, circa ogni ", " at regular intervals, about every ") + Durata(ogni)
                        + Lingua.T(". Spesso serve a controllare novità o aggiornamenti; da solo non indica un problema.", ". This is often a check for news or updates and is not a problem in itself."));
                    break;
                }
            }
            return r;
        }
    }
}
