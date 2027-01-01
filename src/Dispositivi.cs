// Dispositivi e porte della rete locale. Nessuna richiesta esce verso internet.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.NetworkInformation;
    using System.Net.Sockets;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;

    public static class Dati
    {
        /// <summary>File incluso nel progetto: dentro l'exe se cartellaApp è null.</summary>
        public static StreamReader Apri(string cartellaApp, string nome)
        {
            Stream s = cartellaApp == null ? Assembly.GetExecutingAssembly().GetManifestResourceStream(nome) : File.OpenRead(Path.Combine(cartellaApp, "dati", nome));
            if (s == null) throw new FileNotFoundException(nome);
            return new StreamReader(s, Encoding.UTF8);
        }

        public static List<string[]> LeggiTabella(string file)
        {
            return File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8).Select(r => r.Split('\t')).ToList() : new List<string[]>();
        }

        public static void ScriviTabella(string file, IEnumerable<string[]> righe)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string nuovo = file + ".nuovo";
            File.WriteAllLines(nuovo, righe.Select(r => string.Join("\t", r.Select(c => (c ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')))), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(nuovo, file, null); else File.Move(nuovo, file);
        }

        /// <summary>Esegue n compiti su più fili e aspetta la fine.</summary>
        public static void InParallelo(int n, int fili, Action<int> compito)
        {
            int prossimo = -1;
            List<Thread> t = new List<Thread>();
            for (int f = 0; f < Math.Min(n, fili); f++)
            {
                Thread x = new Thread(delegate()
                {
                    for (int i = Interlocked.Increment(ref prossimo); i < n; i = Interlocked.Increment(ref prossimo))
                    {
                        try { compito(i); }
                        catch (Exception) { } // un dispositivo che non risponde non ferma gli altri
                    }
                }, 256 * 1024);
                x.IsBackground = true;
                x.Start();
                t.Add(x);
            }
            foreach (Thread x in t) x.Join();
        }
    }

    public class Dispositivo
    {
        public string Mac, Indirizzo, Nome = "", NomeScelto = "", Produttore = "";
        public DateTime Prima, Ultima;
        public bool Presente, Nuovo, Router, Questo;
    }

    public class Lan
    {
        public IPAddress Mio, Gateway;
        public string MacMio, MacGateway;
        public int Prefisso;
    }

    public class Produttori
    {
        readonly Dictionary<string, string> nomi = new Dictionary<string, string>();

        public Produttori(StreamReader elenco)
        {
            using (elenco)
                for (string r = elenco.ReadLine(); r != null; r = elenco.ReadLine())
                    if (r.Length > 7) nomi[r.Substring(0, 6)] = r.Substring(7);
        }

        public string Trova(string mac)
        {
            string n, p = mac.Replace(":", "").Substring(0, 6);
            if (nomi.TryGetValue(p, out n)) return n;
            // Il secondo bit indica un indirizzo inventato dal dispositivo per non farsi tracciare.
            return (Convert.ToInt32(p.Substring(0, 2), 16) & 2) != 0 ? "*" : "";
        }
    }

    public static class ScansioneLan
    {
        [DllImport("iphlpapi.dll")]
        static extern int SendARP(uint destinazione, uint origine, byte[] mac, ref int lunghezza);

        public static Lan Trova()
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                // Solo schede vere: una VPN non è la rete di casa.
                if (n.OperationalStatus != OperationalStatus.Up || (n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211
                    && n.NetworkInterfaceType != NetworkInterfaceType.Ethernet && n.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet)) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                GatewayIPAddressInformation g = p.GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && Porte.Consentito(x.Address));
                UnicastIPAddressInformation u = p.UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && Porte.Consentito(x.Address));
                if (g == null || u == null) continue;
                string mac = Arp(g.Address, u.Address);
                if (mac == null) continue; // un gateway senza indirizzo fisico non è un router di casa
                return new Lan
                {
                    Mio = u.Address, Gateway = g.Address, MacGateway = mac, MacMio = Mac(n.GetPhysicalAddress().GetAddressBytes()),
                    Prefisso = u.IPv4Mask.GetAddressBytes().Sum(b => Convert.ToString(b, 2).Count(c => c == '1'))
                };
            }
            return null;
        }

        static string Mac(byte[] b) { return BitConverter.ToString(b, 0, Math.Min(6, b.Length)).Replace('-', ':'); }

        static string Arp(IPAddress a, IPAddress da)
        {
            byte[] mac = new byte[8];
            int n = mac.Length;
            if (SendARP(BitConverter.ToUInt32(a.GetAddressBytes(), 0), BitConverter.ToUInt32(da.GetAddressBytes(), 0), mac, ref n) != 0 || n < 6) return null;
            return mac.Take(6).All(x => x == 0) ? null : Mac(mac);
        }

        /// <summary>Gli indirizzi da provare, al massimo i 254 vicini al nostro.</summary>
        public static List<IPAddress> Indirizzi(IPAddress mio, int prefisso)
        {
            byte[] b = mio.GetAddressBytes();
            uint ip = (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
            int p = Math.Max(24, Math.Min(30, prefisso));
            uint maschera = uint.MaxValue << (32 - p), rete = ip & maschera, fine = rete | ~maschera;
            List<IPAddress> r = new List<IPAddress>();
            for (uint x = rete + 1; x < fine; x++) r.Add(new IPAddress(new[] { (byte)(x >> 24), (byte)(x >> 16), (byte)(x >> 8), (byte)x }));
            return r;
        }

        public static List<Dispositivo> Cerca(Lan lan, Produttori produttori)
        {
            List<IPAddress> ip = Indirizzi(lan.Mio, lan.Prefisso);
            Dispositivo[] trovati = new Dispositivo[ip.Count];
            Dati.InParallelo(ip.Count, 64, delegate(int i)
            {
                bool io = ip[i].Equals(lan.Mio);
                string mac = io ? lan.MacMio : Arp(ip[i], lan.Mio);
                if (mac == null) return;
                trovati[i] = new Dispositivo
                {
                    Mac = mac, Indirizzo = ip[i].ToString(), Presente = true, Questo = io, Router = ip[i].Equals(lan.Gateway), Produttore = produttori.Trova(mac),
                    Nome = io ? Environment.MachineName : NomeNetbios(ip[i]) ?? NomeDalRouter(ip[i], lan.Gateway) ?? ""
                };
            });
            return trovati.Where(d => d != null).ToList();
        }

        static byte[] Chiedi(IPAddress a, int porta, byte[] domanda)
        {
            using (UdpClient u = new UdpClient())
            {
                u.Client.ReceiveTimeout = 700;
                u.Connect(a, porta);
                u.Send(domanda, domanda.Length);
                IPEndPoint da = null;
                try { return u.Receive(ref da); }
                catch (SocketException) { return null; }
            }
        }

        static string NomeNetbios(IPAddress a)
        {
            byte[] q = new byte[50];
            q[0] = 0x4D; q[1] = 0x50; q[5] = 1; q[12] = 0x20;
            Encoding.ASCII.GetBytes("CK" + new string('A', 30)).CopyTo(q, 13);
            q[47] = 0x21; q[49] = 1;
            return LeggiNetbios(Chiedi(a, 137, q));
        }

        public static string LeggiNetbios(byte[] r)
        {
            if (r == null || r.Length < 57) return null;
            for (int i = 0; i < r[56] && 57 + i * 18 + 18 <= r.Length; i++)
            {
                int p = 57 + i * 18;
                if (r[p + 15] == 0 && (r[p + 16] & 0x80) == 0) return Pulito(Encoding.ASCII.GetString(r, p, 15));
            }
            return null;
        }

        static string NomeDalRouter(IPAddress a, IPAddress router)
        {
            List<byte> q = new List<byte> { 0x4D, 0x51, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string parte in a.ToString().Split('.').Reverse().Concat(new[] { "in-addr", "arpa" }))
            {
                q.Add((byte)parte.Length);
                q.AddRange(Encoding.ASCII.GetBytes(parte));
            }
            q.AddRange(new byte[] { 0, 0, 12, 0, 1 });
            return LeggiPtr(Chiedi(router, 53, q.ToArray()));
        }

        public static string LeggiPtr(byte[] r)
        {
            if (r == null || r.Length < 12 || (r[3] & 15) != 0 || (r[6] << 8 | r[7]) == 0) return null;
            int p = 12;
            NomeDns(r, ref p);
            p += 4;
            NomeDns(r, ref p);
            if (p + 10 > r.Length || (r[p] << 8 | r[p + 1]) != 12) return null;
            p += 10;
            return Pulito(NomeDns(r, ref p).Split('.')[0]);
        }

        static string NomeDns(byte[] r, ref int p)
        {
            StringBuilder s = new StringBuilder();
            int q = p, salti = 0;
            bool saltato = false;
            while (q < r.Length && r[q] != 0)
            {
                if ((r[q] & 0xC0) == 0xC0)
                {
                    if (q + 1 >= r.Length || ++salti > 10) break; // puntatori in cerchio
                    if (!saltato) p = q + 2;
                    saltato = true;
                    q = (r[q] & 0x3F) << 8 | r[q + 1];
                    continue;
                }
                int n = r[q++];
                if (q + n > r.Length) break;
                if (s.Length > 0) s.Append('.');
                s.Append(Encoding.ASCII.GetString(r, q, n));
                q += n;
            }
            if (!saltato) p = q + 1;
            return s.ToString();
        }

        // Il nome lo decide il dispositivo: si tengono solo caratteri innocui.
        static string Pulito(string s)
        {
            s = new string(s.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ' ' || c == '.').ToArray()).Trim();
            return s.Length == 0 ? null : s.Length > 40 ? s.Substring(0, 40) : s;
        }
    }

    /// <summary>Dispositivi già visti, divisi per rete (riconosciuta dal router).</summary>
    public class ArchivioDispositivi
    {
        readonly string file, fileControllo;
        readonly Dictionary<string, Dispositivo> noti = new Dictionary<string, Dispositivo>();

        public ArchivioDispositivi(string cartella)
        {
            file = Path.Combine(cartella, "dispositivi.tsv");
            fileControllo = Path.Combine(cartella, "controlla-rete");
            foreach (string[] v in Dati.LeggiTabella(file))
            {
                DateTime a, b;
                if (v.Length < 8 || !DateTime.TryParseExact(v[6], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out a)
                    || !DateTime.TryParseExact(v[7], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out b)) continue;
                noti[v[0] + "|" + v[1]] = new Dispositivo { Mac = v[1], NomeScelto = v[2], Nome = v[3], Produttore = v[4], Indirizzo = v[5], Prima = a, Ultima = b };
            }
        }

        /// <summary>Aggiorna l'elenco e restituisce i dispositivi mai visti. La prima volta nessuno è "nuovo".</summary>
        public List<Dispositivo> Unisci(string rete, List<Dispositivo> trovati, DateTime ora)
        {
            bool primaVolta = !noti.Keys.Any(k => k.StartsWith(rete + "|", StringComparison.Ordinal));
            List<Dispositivo> nuovi = new List<Dispositivo>();
            foreach (Dispositivo d in Elenco(rete)) d.Presente = false;
            foreach (Dispositivo t in trovati)
            {
                Dispositivo n;
                if (!noti.TryGetValue(rete + "|" + t.Mac, out n))
                {
                    noti[rete + "|" + t.Mac] = n = t;
                    n.Prima = ora;
                    n.Nuovo = !primaVolta;
                    if (n.Nuovo) nuovi.Add(n);
                }
                n.Presente = true; n.Ultima = ora; n.Indirizzo = t.Indirizzo; n.Produttore = t.Produttore; n.Router = t.Router; n.Questo = t.Questo;
                if (t.Nome != "") n.Nome = t.Nome;
            }
            Salva();
            return nuovi;
        }

        public List<Dispositivo> Elenco(string rete)
        {
            return noti.Where(n => n.Key.StartsWith(rete + "|", StringComparison.Ordinal)).Select(n => n.Value)
                .OrderByDescending(d => d.Presente).ThenByDescending(d => d.Nuovo).ThenBy(d => d.Indirizzo.Length).ThenBy(d => d.Indirizzo, StringComparer.Ordinal).ToList();
        }

        public void Salva()
        {
            Dati.ScriviTabella(file, noti.Select(n => new[] { n.Key.Split('|')[0], n.Value.Mac, n.Value.NomeScelto, n.Value.Nome, n.Value.Produttore, n.Value.Indirizzo,
                n.Value.Prima.ToString("s", CultureInfo.InvariantCulture), n.Value.Ultima.ToString("s", CultureInfo.InvariantCulture) }));
        }

        public void Dimentica() { File.Delete(file); noti.Clear(); }

        /// <summary>Rete da controllare da soli, scelta dall'utente: altrove non si cerca mai in automatico.</summary>
        public string Controllata
        {
            get { return File.Exists(fileControllo) ? File.ReadAllText(fileControllo).Trim() : null; }
            set
            {
                if (value == null) { File.Delete(fileControllo); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(fileControllo));
                File.WriteAllText(fileControllo, value);
            }
        }
    }

    public class PortaAperta
    {
        public int Numero;
        public string Programma = "";
        public bool SoloQuestoPc;
    }

    public static class Porte
    {
        [DllImport("iphlpapi.dll")]
        static extern int GetExtendedTcpTable(IntPtr tabella, ref int dimensione, bool ordina, int famiglia, int classe, int riservato);

        static readonly object[,] Note =
        {
            { 21, "Trasferimento file (FTP), senza cifratura", "File transfer (FTP), unencrypted", true }, { 22, "Accesso remoto cifrato (SSH)", "Encrypted remote access (SSH)", false },
            { 23, "Accesso remoto senza cifratura (Telnet): meglio spegnerlo", "Unencrypted remote access (Telnet): better turned off", true },
            { 53, "Traduzione dei nomi dei siti (DNS), normale su un router", "Site name lookup (DNS), normal on a router", false },
            { 80, "Pagina web senza cifratura, spesso il pannello di gestione", "Unencrypted web page, often the admin panel", false },
            { 135, "Servizio interno di Windows", "Windows internal service", false }, { 139, "Condivisione file di Windows (vecchio tipo)", "Windows file sharing (older type)", false },
            { 443, "Pagina web cifrata", "Encrypted web page", false }, { 445, "Condivisione file e stampanti di Windows", "Windows file and printer sharing", false },
            { 515, "Stampante", "Printer", false }, { 548, "Condivisione file Apple", "Apple file sharing", false },
            { 554, "Video in diretta, tipico delle telecamere", "Live video, typical of cameras", true }, { 631, "Stampante", "Printer", false },
            { 1883, "Domotica (MQTT), senza cifratura", "Smart home (MQTT), unencrypted", true }, { 2049, "Condivisione file (NFS)", "File sharing (NFS)", false },
            { 3306, "Database MySQL", "MySQL database", true }, { 3389, "Desktop remoto di Windows", "Windows Remote Desktop", true },
            { 5000, "Pannello di un NAS o altro servizio", "NAS panel or another service", false }, { 5001, "Pannello cifrato di un NAS", "Encrypted NAS panel", false },
            { 5357, "Ricerca dispositivi di Windows", "Windows device discovery", false }, { 5432, "Database PostgreSQL", "PostgreSQL database", true },
            { 5900, "Controllo remoto dello schermo (VNC)", "Remote screen control (VNC)", true }, { 6379, "Database Redis, spesso senza password", "Redis database, often without a password", true },
            { 7547, "Gestione del router da parte dell'operatore", "Router management by your provider", false }, { 8000, "Pagina web alternativa", "Alternative web page", false },
            { 8080, "Pagina web alternativa", "Alternative web page", false }, { 8443, "Pagina web cifrata alternativa", "Alternative encrypted web page", false },
            { 8888, "Pagina web alternativa", "Alternative web page", false }, { 9100, "Stampante", "Printer", false }, { 32400, "Plex (film e musica)", "Plex (movies and music)", false }
        };

        public static int[] Comuni { get { return Enumerable.Range(0, Note.GetLength(0)).Select(i => (int)Note[i, 0]).ToArray(); } }

        public static string Spiega(int porta)
        {
            for (int i = 0; i < Note.GetLength(0); i++) if ((int)Note[i, 0] == porta) return Lingua.T((string)Note[i, 1], (string)Note[i, 2]);
            return porta >= 49152 ? Lingua.T("Porta temporanea, scelta al momento dal programma", "Temporary port, picked by the program") : Lingua.T("Uso non riconosciuto", "Unrecognized use");
        }

        public static bool DaControllare(int porta)
        {
            for (int i = 0; i < Note.GetLength(0); i++) if ((int)Note[i, 0] == porta) return (bool)Note[i, 3];
            return false;
        }

        /// <summary>Solo indirizzi privati: non si controllano dispositivi su internet.</summary>
        public static bool Consentito(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168));
        }

        public static List<PortaAperta> Controlla(IPAddress ip)
        {
            if (!Consentito(ip)) throw new ArgumentException(Lingua.T("Posso controllare solo dispositivi della rete locale.", "I can only check devices on the local network."));
            int[] porte = Comuni;
            bool[] aperte = new bool[porte.Length];
            Dati.InParallelo(porte.Length, 10, delegate(int i)
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult a = c.BeginConnect(ip, porte[i], null, null);
                    if (!a.AsyncWaitHandle.WaitOne(900)) return;
                    c.EndConnect(a);
                    aperte[i] = true;
                }
            });
            return porte.Where((p, i) => aperte[i]).Select(p => new PortaAperta { Numero = p }).ToList();
        }

        public static List<PortaAperta> QuestoPc(Func<int, Identita> identifica)
        {
            List<PortaAperta> r = new List<PortaAperta>();
            Leggi(2, r, identifica);
            Leggi(23, r, identifica);
            return r.GroupBy(p => p.Numero + "|" + p.Programma).Select(g => new PortaAperta { Numero = g.First().Numero, Programma = g.First().Programma, SoloQuestoPc = g.All(p => p.SoloQuestoPc) })
                .OrderBy(p => p.SoloQuestoPc).ThenBy(p => p.Numero).ToList();
        }

        static void Leggi(int famiglia, List<PortaAperta> r, Func<int, Identita> identifica)
        {
            bool v6 = famiglia == 23;
            int dim = 0, riga = v6 ? 56 : 24;
            GetExtendedTcpTable(IntPtr.Zero, ref dim, false, famiglia, 3, 0);
            for (int prova = 0; prova < 4; prova++)
            {
                dim += 4096;
                IntPtr p = Marshal.AllocHGlobal(dim);
                try
                {
                    int esito = GetExtendedTcpTable(p, ref dim, false, famiglia, 3, 0);
                    if (esito == 122) continue;
                    if (esito != 0) throw new Win32Exception(esito);
                    for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++)
                    {
                        byte[] d = new byte[riga];
                        Marshal.Copy(IntPtr.Add(p, 4 + i * riga), d, 0, riga);
                        int porta = v6 ? 20 : 8;
                        IPAddress ip = Lettore.Normalizza(new IPAddress(d.Skip(v6 ? 0 : 4).Take(v6 ? 16 : 4).ToArray()));
                        r.Add(new PortaAperta { Numero = d[porta] << 8 | d[porta + 1], Programma = identifica(BitConverter.ToInt32(d, v6 ? 52 : 20)).Nome, SoloQuestoPc = IPAddress.IsLoopback(ip) });
                    }
                    return;
                }
                finally { Marshal.FreeHGlobal(p); }
            }
        }
    }
}
