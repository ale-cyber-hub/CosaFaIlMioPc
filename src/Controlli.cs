// Controllo di link, file e password.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Runtime.InteropServices;
    using System.Security.Cryptography;
    using System.Security.Cryptography.X509Certificates;
    using System.Text;

    public class PassoLink { public Uri Url; public int Codice; }

    public static class Link
    {
        static readonly string[] Accorciatori = { "bit.ly", "tinyurl.com", "t.co", "goo.gl", "is.gd", "cutt.ly", "ow.ly", "rebrand.ly", "shorturl.at", "t.ly", "buff.ly", "tiny.cc", "lnkd.in" };

        public static Uri Leggi(string testo)
        {
            string s = (testo ?? "").Trim();
            if (s != "" && s.IndexOf("://", StringComparison.Ordinal) < 0) s = "https://" + s;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") || u.Host == "")
                throw new FormatException(Lingua.T("Non sembra un indirizzo web valido.", "This doesn't look like a valid web address."));
            return u;
        }

        /// <summary>Indizi leggibili dal solo indirizzo, senza collegarsi.</summary>
        public static List<string> Indizi(Uri u)
        {
            List<string> r = new List<string>();
            IPAddress ip;
            if (u.UserInfo != "") r.Add(Lingua.T("Contiene una @: ciò che la precede non è il sito. Il sito vero è ", "It contains an @: what comes before it is not the site. The real site is ") + u.DnsSafeHost + ".");
            if (IPAddress.TryParse(u.DnsSafeHost, out ip)) r.Add(Lingua.T("Usa un numero al posto del nome del sito: è insolito per un sito vero.", "It uses a number instead of a site name, which is unusual for a real site."));
            if (u.IdnHost.Split('.').Any(p => p.StartsWith("xn--", StringComparison.OrdinalIgnoreCase)))
                r.Add(Lingua.T("Contiene lettere speciali che possono imitare un altro sito. Nome reale: ", "It contains special letters that can imitate another site. Real name: ") + u.IdnHost + ".");
            if (u.Scheme == "http") r.Add(Lingua.T("Non è cifrato: non scriverci password o dati personali.", "It is not encrypted: don't enter passwords or personal data."));
            if (Accorciatori.Contains(u.Host.ToLowerInvariant())) r.Add(Lingua.T("È un link accorciato: nasconde la destinazione.", "This is a shortened link: it hides the destination."));
            if (!u.IsDefaultPort) r.Add(Lingua.T("Usa una porta insolita: ", "It uses an unusual port: ") + u.Port + ".");
            return r;
        }

        /// <summary>Segue i reindirizzamenti uno alla volta, senza scaricare le pagine e senza cookie.</summary>
        public static List<PassoLink> Segui(Uri u, out string nota)
        {
            List<PassoLink> r = new List<PassoLink>();
            nota = null;
            for (int i = 0; i < 10; i++)
            {
                if (Dns.GetHostAddresses(u.DnsSafeHost).Any(a => IPAddress.IsLoopback(a) || CosaFaIlMioPc.Registro.ReteLocale(Lettore.Normalizza(a))))
                {
                    nota = Lingua.T("Punta a un dispositivo della tua rete: mi fermo qui senza contattarlo.", "It points to a device on your network: I stopped without contacting it.");
                    r.Add(new PassoLink { Url = u });
                    return r;
                }
                string dove;
                int codice = Chiedi(u, "HEAD", out dove);
                if (codice == 405 || codice == 501 || codice == 403 || codice == 404) codice = Chiedi(u, "GET", out dove); // alcuni siti rifiutano HEAD
                r.Add(new PassoLink { Url = u, Codice = codice });
                Uri poi;
                if (codice < 300 || codice > 399 || string.IsNullOrEmpty(dove)) return r;
                if (!Uri.TryCreate(u, dove, out poi) || (poi.Scheme != "http" && poi.Scheme != "https"))
                {
                    nota = Lingua.T("Prova ad aprire qualcosa che non è una pagina web: ", "It tries to open something that isn't a web page: ") + (dove.Length > 120 ? dove.Substring(0, 120) + "..." : dove);
                    return r;
                }
                u = poi;
            }
            nota = Lingua.T("Troppi passaggi: mi sono fermato dopo 10.", "Too many hops: I stopped after 10.");
            return r;
        }

        static int Chiedi(Uri u, string metodo, out string dove)
        {
            HttpWebRequest q = Web.Richiesta(u);
            q.Method = metodo;
            q.AllowAutoRedirect = false;
            WebResponse w;
            try { w = q.GetResponse(); }
            catch (WebException e) { if (e.Response == null) throw; w = e.Response; }
            using (w)
            {
                dove = w.Headers["Location"];
                int codice = (int)((HttpWebResponse)w).StatusCode;
                q.Abort(); // il contenuto della pagina non si scarica
                return codice;
            }
        }
    }

    public static class Web
    {
        static Web() { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } // TLS 1.2

        public static HttpWebRequest Richiesta(Uri u)
        {
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(u);
            q.Timeout = q.ReadWriteTimeout = 10000;
            q.UserAgent = "CosaFaIlMioPc";
            return q;
        }
    }

    public static class PasswordViolate
    {
        public static string Impronta(string password)
        {
            using (SHA1 s = SHA1.Create()) return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(password))).Replace("-", "");
        }

        /// <summary>Invia solo i primi 5 caratteri dell'impronta; il confronto finale avviene qui.</summary>
        public static long Cerca(string password)
        {
            string h = Impronta(password);
            HttpWebRequest q = Web.Richiesta(new Uri("https://api.pwnedpasswords.com/range/" + h.Substring(0, 5)));
            q.Headers["Add-Padding"] = "true"; // risposte di lunghezza simile: non si capisce quale gruppo è stato chiesto
            using (WebResponse w = q.GetResponse())
            using (StreamReader l = new StreamReader(w.GetResponseStream())) return Conta(l.ReadToEnd(), h);
        }

        public static long Conta(string risposta, string impronta)
        {
            foreach (string r in risposta.Split('\n'))
            {
                string[] v = r.Trim().Split(':');
                long n;
                if (v.Length == 2 && v[0].Equals(impronta.Substring(5), StringComparison.OrdinalIgnoreCase) && long.TryParse(v[1], out n)) return n;
            }
            return 0;
        }
    }

    public class EsameFile
    {
        public string Md5, Sha1, Sha256, Tipo, Firmatario;
        public long Dimensione;
        public int Firma; // 0 valida, 1 assente, 2 non valida
        public List<string> Avvisi = new List<string>();
    }

    public static class ControlloFile
    {
        static readonly string[] Eseguibili = { ".exe", ".scr", ".com", ".pif", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".hta", ".msi", ".lnk", ".dll", ".jar", ".reg" };
        static readonly string[] Innocui = { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".jpg", ".jpeg", ".png", ".gif", ".mp3", ".mp4", ".zip" };

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern uint WinVerifyTrust(IntPtr finestra, ref Guid azione, IntPtr dati);

        public static EsameFile Esamina(string percorso)
        {
            EsameFile r = new EsameFile();
            byte[] inizio = new byte[16];
            using (FileStream f = new FileStream(percorso, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (MD5 a = MD5.Create())
            using (SHA1 b = SHA1.Create())
            using (SHA256 c = SHA256.Create())
            {
                r.Dimensione = f.Length;
                byte[] t = new byte[1 << 20];
                bool primo = true;
                for (int n = f.Read(t, 0, t.Length); n > 0; n = f.Read(t, 0, t.Length))
                {
                    if (primo) Array.Copy(t, inizio, Math.Min(n, 16));
                    primo = false;
                    foreach (HashAlgorithm h in new HashAlgorithm[] { a, b, c }) h.TransformBlock(t, 0, n, null, 0);
                }
                foreach (HashAlgorithm h in new HashAlgorithm[] { a, b, c }) h.TransformFinalBlock(t, 0, 0);
                r.Md5 = Esa(a.Hash); r.Sha1 = Esa(b.Hash); r.Sha256 = Esa(c.Hash);
            }
            string tipo = Riconosci(inizio);
            r.Tipo = tipo == "exe" ? Lingua.T("programma di Windows", "Windows program") : tipo ?? Lingua.T("non riconosciuto dal contenuto", "not recognized from its content");
            Nome(Path.GetFileName(percorso), tipo, r.Avvisi);
            r.Firma = Firma(percorso);
            if (r.Firma != 1)
            {
                try { r.Firmatario = new X509Certificate2(X509Certificate.CreateFromSignedFile(percorso)).GetNameInfo(X509NameType.SimpleName, false); }
                catch (CryptographicException) { }
            }
            return r;
        }

        static string Esa(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

        public static string Riconosci(byte[] b)
        {
            string s = new string(b.Select(x => (char)x).ToArray());
            if (s.StartsWith("MZ", StringComparison.Ordinal)) return "exe";
            if (s.StartsWith("%PDF", StringComparison.Ordinal)) return "PDF";
            if (s.StartsWith("PK\x03\x04", StringComparison.Ordinal)) return "ZIP / Office / JAR";
            if (b[0] == 0xFF && b[1] == 0xD8) return "JPEG";
            if (s.Substring(1).StartsWith("PNG", StringComparison.Ordinal)) return "PNG";
            if (s.StartsWith("GIF8", StringComparison.Ordinal)) return "GIF";
            if (s.StartsWith("Rar!", StringComparison.Ordinal)) return "RAR";
            if (s.StartsWith("7z\xBC\xAF", StringComparison.Ordinal)) return "7-Zip";
            if (b[0] == 0xD0 && b[1] == 0xCF && b[2] == 0x11 && b[3] == 0xE0) return Lingua.T("vecchio formato Office o MSI", "older Office format or MSI");
            return null;
        }

        public static void Nome(string nome, string tipo, List<string> avvisi)
        {
            string e = Path.GetExtension(nome).ToLowerInvariant(), prima = Path.GetExtension(Path.GetFileNameWithoutExtension(nome).TrimEnd()).ToLowerInvariant();
            if (Eseguibili.Contains(e) && Innocui.Contains(prima))
                avvisi.Add(Lingua.T("Ha una doppia estensione: sembra un documento ma è un programma. È un trucco comune.", "It has a double extension: it looks like a document but is a program. This is a common trick."));
            if (tipo == "exe" && Innocui.Contains(e))
                avvisi.Add(Lingua.T("Il contenuto è un programma, ma il nome dice ", "The content is a program, but the name says ") + e + Lingua.T(". Non aprirlo.", ". Don't open it."));
            if (nome.IndexOf('\u202E') >= 0)
                avvisi.Add(Lingua.T("Il nome contiene un carattere nascosto che ne inverte una parte. Non aprirlo.", "The name contains a hidden character that reverses part of it. Don't open it."));
        }

        // WinVerifyTrust senza finestre e senza contattare internet.
        static int Firma(string percorso)
        {
            IntPtr nome = Marshal.StringToHGlobalUni(percorso), file = Marshal.AllocHGlobal(32), dati = Marshal.AllocHGlobal(88);
            try
            {
                Marshal.Copy(new byte[32], 0, file, 32);
                Marshal.Copy(new byte[88], 0, dati, 88);
                Marshal.WriteInt32(file, 32);
                Marshal.WriteIntPtr(file, 8, nome);
                Marshal.WriteInt32(dati, 88);
                Marshal.WriteInt32(dati, 24, 2);       // nessuna finestra
                Marshal.WriteInt32(dati, 32, 1);       // si controlla un file
                Marshal.WriteIntPtr(dati, 40, file);
                Marshal.WriteInt32(dati, 72, 0x1010);  // niente revoche, solo dati già presenti
                Guid g = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                uint esito = WinVerifyTrust(new IntPtr(-1), ref g, dati);
                return esito == 0 ? 0 : esito == 0x800B0100 || esito == 0x800B0003 || esito == 0x800B0001 ? 1 : 2;
            }
            finally { Marshal.FreeHGlobal(nome); Marshal.FreeHGlobal(file); Marshal.FreeHGlobal(dati); }
        }
    }
}
