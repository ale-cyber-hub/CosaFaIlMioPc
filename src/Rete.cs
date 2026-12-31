// Raccolta dati: eventi di sistema (ETW, serve amministratore) e tabella TCP (modalità limitata).
// Legge solo indirizzi, porte, quantità di dati e nomi DNS: mai il contenuto del traffico.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Management;
    using System.Net;
    using System.Net.NetworkInformation;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;

    public enum TipoEvento { Connessione, Inviati, Ricevuti }

    public class EventoRete
    {
        public int Pid;
        public TipoEvento Tipo;
        public bool Udp;
        public IPAddress Remoto;
        public int PortaRemota;
        public int PortaLocale;
        public long Byte;
    }

    public class EventoDns
    {
        public string Nome;
        public List<IPAddress> Indirizzi = new List<IPAddress>();
    }

    /// <summary>Interpreta i dati grezzi degli eventi. Separato da ETW per poterlo provare.</summary>
    public static class Lettore
    {
        public static EventoRete LeggiRete(int id, byte[] d, HashSet<IPAddress> locali)
        {
            TipoEvento tipo; bool udp = false, v6 = false;
            switch (id)
            {
                case 10: tipo = TipoEvento.Inviati; break;
                case 11: tipo = TipoEvento.Ricevuti; break;
                case 12: case 15: tipo = TipoEvento.Connessione; break;
                case 26: tipo = TipoEvento.Inviati; v6 = true; break;
                case 27: tipo = TipoEvento.Ricevuti; v6 = true; break;
                case 28: case 31: tipo = TipoEvento.Connessione; v6 = true; break;
                case 42: tipo = TipoEvento.Inviati; udp = true; break;
                case 43: tipo = TipoEvento.Ricevuti; udp = true; break;
                case 58: tipo = TipoEvento.Inviati; udp = true; v6 = true; break;
                case 59: tipo = TipoEvento.Ricevuti; udp = true; v6 = true; break;
                default: return null;
            }
            int n = v6 ? 16 : 4;
            if (d.Length < 8 + 2 * n + 4) return null;
            IPAddress a = Indirizzo(d, 8, n), b = Indirizzo(d, 8 + n, n);
            int pa = Porta(d, 8 + 2 * n), pb = Porta(d, 10 + 2 * n);
            // "a" di norma è il lato remoto; se invece è un indirizzo di questo PC, si scambia.
            if (locali.Contains(a))
            {
                if (locali.Contains(b)) return null; // traffico interno al PC
                IPAddress t = a; a = b; b = t;
                int p = pa; pa = pb; pb = p;
            }
            if (IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)) return null;
            return new EventoRete
            {
                Pid = BitConverter.ToInt32(d, 0),
                Byte = tipo == TipoEvento.Connessione ? 0 : BitConverter.ToUInt32(d, 4),
                Tipo = tipo, Udp = udp, Remoto = a, PortaRemota = pa, PortaLocale = pb
            };
        }

        // Evento 3008: nome, tipo (4 byte), opzioni (8), stato (4), risultati.
        public static EventoDns LeggiDns(byte[] d)
        {
            int pos = 0;
            string nome = Testo(d, ref pos);
            pos += 16;
            if (string.IsNullOrEmpty(nome) || pos >= d.Length) return null;
            EventoDns e = new EventoDns { Nome = nome.TrimEnd('.').ToLowerInvariant() };
            foreach (string pezzo in Testo(d, ref pos).Split(';'))
            {
                IPAddress ip;
                string s = pezzo.Trim();
                if ((s.Contains(".") || s.Contains(":")) && IPAddress.TryParse(s, out ip))
                    e.Indirizzi.Add(Normalizza(ip));
            }
            return e.Indirizzi.Count == 0 ? null : e;
        }

        public static IPAddress Normalizza(IPAddress ip)
        {
            if (ip.IsIPv4MappedToIPv6) return ip.MapToIPv4();
            return ip.GetAddressBytes().Length == 16 ? new IPAddress(ip.GetAddressBytes()) : ip;
        }

        // Avvio di un processo (evento 1): serve a riconoscere i programmi che si chiudono subito.
        public static string LeggiAvvio(int versione, byte[] d, out int pid)
        {
            pid = d.Length >= 4 ? BitConverter.ToInt32(d, 0) : 0;
            int pos = versione == 0 ? 20 : versione < 3 ? 24 : 48;
            if (versione >= 3)
            {
                if (d.Length < 50) return null;
                pos += 8 + 4 * d[49]; // identificativo di sicurezza, di lunghezza variabile
            }
            string s = Testo(d, ref pos);
            return s.Length == 0 ? null : s;
        }

        static IPAddress Indirizzo(byte[] d, int pos, int n)
        {
            byte[] b = new byte[n];
            Buffer.BlockCopy(d, pos, b, 0, n);
            return Normalizza(new IPAddress(b));
        }

        static int Porta(byte[] d, int pos) { return (d[pos] << 8) | d[pos + 1]; }

        static string Testo(byte[] d, ref int pos)
        {
            StringBuilder s = new StringBuilder();
            while (pos + 1 < d.Length)
            {
                char c = (char)BitConverter.ToUInt16(d, pos);
                pos += 2;
                if (c == '\0') break;
                s.Append(c);
            }
            return s.ToString();
        }

        public static HashSet<IPAddress> IndirizziLocali()
        {
            HashSet<IPAddress> r = new HashSet<IPAddress> { IPAddress.Loopback, IPAddress.IPv6Loopback };
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    foreach (UnicastIPAddressInformation u in n.GetIPProperties().UnicastAddresses)
                        r.Add(Normalizza(u.Address));
                }
                catch (NetworkInformationException) { } // scheda scollegata nel frattempo
            }
            return r;
        }
    }

    /// <summary>Sessione ETW in tempo reale. Richiede i permessi di amministratore.</summary>
    public sealed class SessioneEtw : IDisposable
    {
        const string NomeSessione = "CosaFaIlMioPc";
        static readonly Guid ReteKernel = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");
        static readonly Guid ClientDns = new Guid("1C95126E-7EEA-49A9-A3FE-A378B03DDB4D");

        static readonly Guid ProcessiKernel = new Guid("22FB2CD6-0E7B-422B-A0C7-2FAD1FD0E716");

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate void CallbackEvento(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int StartTraceW(out ulong sessione, string nome, IntPtr proprieta);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int ControlTraceW(ulong sessione, string nome, IntPtr proprieta, uint codice);
        [DllImport("advapi32.dll")]
        static extern int EnableTraceEx2(ulong sessione, ref Guid provider, uint codice, byte livello,
            ulong qualsiasi, ulong tutte, uint attesa, IntPtr parametri);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll")]
        static extern int ProcessTrace([In] ulong[] handle, uint quanti, IntPtr inizio, IntPtr fine);
        [DllImport("advapi32.dll")]
        static extern int CloseTrace(ulong handle);

        readonly Action<EventoRete> suRete;
        readonly Action<int, EventoDns> suDns;
        readonly Action<int, string> suAvvio;
        readonly CallbackEvento callback; // tenuto vivo finché Windows può chiamarlo
        readonly Timer aggiornaLocali;
        volatile HashSet<IPAddress> locali = Lettore.IndirizziLocali();
        IntPtr nomePtr, logfile;
        ulong lettura = ulong.MaxValue;
        Thread filo;
        bool chiusa;

        public volatile string UltimoErrore;

        public SessioneEtw(Action<EventoRete> suRete, Action<int, EventoDns> suDns, Action<int, string> suAvvio)
        {
            if (IntPtr.Size != 8) throw new PlatformNotSupportedException("Serve Windows a 64 bit.");
            this.suRete = suRete;
            this.suDns = suDns;
            this.suAvvio = suAvvio;
            callback = Ricevi;
            aggiornaLocali = new Timer(delegate
            {
                try { locali = Lettore.IndirizziLocali(); }
                catch (NetworkInformationException) { }
            }, null, 15000, 15000);
            try { Avvia(); }
            catch { Dispose(); throw; }
        }

        void Avvia()
        {
            Ferma(); // sessione rimasta aperta da una chiusura improvvisa
            ulong sessione;
            IntPtr p = Proprieta();
            try { Controlla(StartTraceW(out sessione, NomeSessione, p)); }
            finally { Marshal.FreeHGlobal(p); }

            Guid g = ProcessiKernel;
            Controlla(EnableTraceEx2(sessione, ref g, 1, 5, 0x10, 0, 0, IntPtr.Zero));
            g = ReteKernel;
            Controlla(EnableTraceEx2(sessione, ref g, 1, 5, 0x30, 0, 0, IntPtr.Zero));
            g = ClientDns;
            Controlla(EnableTraceEx2(sessione, ref g, 1, 5, 0, 0, 0, IntPtr.Zero));

            // EVENT_TRACE_LOGFILEW a 64 bit: scritta per offset, servono solo tre campi.
            nomePtr = Marshal.StringToHGlobalUni(NomeSessione);
            logfile = Zeri(512);
            Marshal.WriteIntPtr(logfile, 8, nomePtr);
            Marshal.WriteInt32(logfile, 28, 0x10000100); // tempo reale + EVENT_RECORD
            Marshal.WriteIntPtr(logfile, 424, Marshal.GetFunctionPointerForDelegate(callback));
            lettura = OpenTraceW(logfile);
            if (lettura == ulong.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error());

            filo = new Thread(delegate()
            {
                int esito = ProcessTrace(new ulong[] { lettura }, 1, IntPtr.Zero, IntPtr.Zero);
                if (!chiusa) UltimoErrore = "La raccolta si è interrotta (codice " + esito + ").";
            });
            filo.IsBackground = true;
            filo.Start();
        }

        void Ricevi(IntPtr r)
        {
            try // un'eccezione non deve mai arrivare al codice di Windows
            {
                int id = (ushort)Marshal.ReadInt16(r, 40);
                int lunghezza = (ushort)Marshal.ReadInt16(r, 86);
                IntPtr dati = Marshal.ReadIntPtr(r, 96);
                if (lunghezza == 0 || dati == IntPtr.Zero) return;
                int provider = Marshal.ReadInt32(r, 24);
                bool rete = provider == 0x7DD42A49, dns = provider == 0x1C95126E && id == 3008;
                bool avvio = provider == 0x22FB2CD6 && id == 1;
                if (!rete && !dns && !avvio) return;
                byte[] d = new byte[lunghezza];
                Marshal.Copy(dati, d, 0, lunghezza);
                if (rete)
                {
                    EventoRete e = Lettore.LeggiRete(id, d, locali);
                    if (e != null) suRete(e);
                }
                else if (avvio)
                {
                    int pid;
                    string percorso = Lettore.LeggiAvvio(Marshal.ReadByte(r, 42), d, out pid);
                    if (percorso != null) suAvvio(pid, percorso);
                }
                else
                {
                    EventoDns e = Lettore.LeggiDns(d);
                    if (e != null) suDns(Marshal.ReadInt32(r, 12), e);
                }
            }
            catch (Exception ex) { UltimoErrore = "Evento non letto: " + ex.Message; }
        }

        static IntPtr Zeri(int n)
        {
            IntPtr p = Marshal.AllocHGlobal(n);
            Marshal.Copy(new byte[n], 0, p, n);
            return p;
        }

        static IntPtr Proprieta() // EVENT_TRACE_PROPERTIES + spazio per i nomi
        {
            IntPtr p = Zeri(2048);
            Marshal.WriteInt32(p, 0, 2048);
            Marshal.WriteInt32(p, 40, 1);         // orologio ad alta precisione
            Marshal.WriteInt32(p, 44, 0x20000);   // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 256);       // KB per buffer
            Marshal.WriteInt32(p, 52, 16);
            Marshal.WriteInt32(p, 56, 128);
            Marshal.WriteInt32(p, 64, 0x100);     // tempo reale
            Marshal.WriteInt32(p, 68, 1);         // consegna ogni secondo
            Marshal.WriteInt32(p, 116, 120);
            return p;
        }

        static void Controlla(int codice) { if (codice != 0) throw new Win32Exception(codice); }

        static void Ferma()
        {
            IntPtr p = Proprieta();
            try { ControlTraceW(0, NomeSessione, p, 1); }
            finally { Marshal.FreeHGlobal(p); }
        }

        public void Dispose()
        {
            if (chiusa) return;
            chiusa = true;
            aggiornaLocali.Dispose();
            Ferma();
            if (lettura != ulong.MaxValue) CloseTrace(lettura);
            // La memoria si libera solo se il filo di lettura è davvero finito.
            if (filo == null || filo.Join(3000))
            {
                Marshal.FreeHGlobal(logfile);
                Marshal.FreeHGlobal(nomePtr);
            }
            GC.KeepAlive(callback);
        }
    }

    /// <summary>Nomi già risolti da Windows: lettura locale, non parte nessuna richiesta in rete.</summary>
    public static class MemoriaDns
    {
        public static List<EventoDns> Leggi()
        {
            List<EventoDns> r = new List<EventoDns>();
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT Entry, Data FROM MSFT_DNSClientCache WHERE Type = 1 OR Type = 28"))
            using (ManagementObjectCollection voci = s.Get())
                foreach (ManagementBaseObject v in voci)
                {
                    IPAddress ip;
                    string nome = v["Entry"] as string;
                    if (string.IsNullOrEmpty(nome) || !IPAddress.TryParse(v["Data"] as string ?? "", out ip)) continue;
                    EventoDns e = new EventoDns { Nome = nome.TrimEnd('.').ToLowerInvariant() };
                    e.Indirizzi.Add(Lettore.Normalizza(ip));
                    r.Add(e);
                }
            return r;
        }
    }

    /// <summary>Fotografia delle connessioni TCP aperte: non richiede permessi speciali.</summary>
    public static class TabellaTcp
    {
        [DllImport("iphlpapi.dll")]
        static extern int GetExtendedTcpTable(IntPtr tabella, ref int dimensione, bool ordina, int famiglia, int classe, int riservato);

        public static List<EventoRete> Leggi()
        {
            List<EventoRete> r = new List<EventoRete>();
            HashSet<IPAddress> locali = Lettore.IndirizziLocali();
            Leggi(2, r, locali);
            Leggi(23, r, locali);
            return r;
        }

        static void Leggi(int famiglia, List<EventoRete> r, HashSet<IPAddress> locali)
        {
            int dim = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref dim, false, famiglia, 4, 0);
            for (int prova = 0; prova < 4; prova++)
            {
                dim += 4096; // la tabella può crescere tra una chiamata e l'altra
                IntPtr p = Marshal.AllocHGlobal(dim);
                try
                {
                    int esito = GetExtendedTcpTable(p, ref dim, false, famiglia, 4, 0);
                    if (esito == 122) continue;
                    if (esito != 0) throw new Win32Exception(esito);
                    bool v6 = famiglia == 23;
                    int riga = v6 ? 56 : 24, n = Marshal.ReadInt32(p);
                    for (int i = 0; i < n; i++)
                    {
                        byte[] d = new byte[riga];
                        Marshal.Copy(IntPtr.Add(p, 4 + i * riga), d, 0, riga);
                        byte[] ip = new byte[v6 ? 16 : 4];
                        Buffer.BlockCopy(d, v6 ? 24 : 12, ip, 0, ip.Length);
                        int pl = v6 ? 20 : 8, pr = v6 ? 44 : 16;
                        IPAddress remoto = Lettore.Normalizza(new IPAddress(ip));
                        int pid = BitConverter.ToInt32(d, v6 ? 52 : 20);
                        if (pid == 0 || locali.Contains(remoto) || IPAddress.IsLoopback(remoto)) continue;
                        r.Add(new EventoRete
                        {
                            Pid = pid, Tipo = TipoEvento.Connessione, Remoto = remoto,
                            PortaLocale = (d[pl] << 8) | d[pl + 1], PortaRemota = (d[pr] << 8) | d[pr + 1]
                        });
                    }
                    return;
                }
                finally { Marshal.FreeHGlobal(p); }
            }
        }
    }
}
