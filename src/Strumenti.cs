// Piccoli strumenti che lavorano sul PC. Solo la ricerca DNS esce in rete.
namespace CosaFaIlMioPc
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Net;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;

    public static class Strumenti
    {
        public static string InBase64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }

        public static string DaBase64(string s)
        {
            s = Regex.Replace(s, @"\s", "").Replace('-', '+').Replace('_', '/').TrimEnd('=');
            byte[] b;
            try { b = Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '=')); }
            catch (FormatException) { throw new FormatException(Lingua.T("Non è un testo Base64 valido.", "This is not valid Base64.")); }
            try { return new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException) { return Lingua.T("Non è testo. In esadecimale: ", "Not text. In hexadecimal: ") + BitConverter.ToString(b).Replace("-", " "); }
        }

        public static string Hash(string s)
        {
            StringBuilder r = new StringBuilder();
            foreach (string n in new[] { "MD5", "SHA1", "SHA256", "SHA512" })
                using (HashAlgorithm h = HashAlgorithm.Create(n))
                    r.AppendLine(n.PadRight(7) + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant());
            return r + Environment.NewLine + Lingua.T("MD5 e SHA1 servono solo per confronti: non sono più sicuri.", "MD5 and SHA1 are for comparison only: they are no longer secure.");
        }

        public static string Jwt(string s)
        {
            string[] v = s.Trim().Split('.');
            if (v.Length != 3) throw new FormatException(Lingua.T("Un JWT ha tre parti separate da punti.", "A JWT has three parts separated by dots."));
            string corpo = DaBase64(v[1]);
            StringBuilder r = new StringBuilder(FormattaJson(DaBase64(v[0])) + Environment.NewLine + FormattaJson(corpo) + Environment.NewLine + Environment.NewLine);
            foreach (string[] c in new[] { new[] { "iat", "Creato: ", "Issued: " }, new[] { "nbf", "Valido da: ", "Valid from: " }, new[] { "exp", "Scade: ", "Expires: " } })
            {
                Match m = Regex.Match(corpo, "\"" + c[0] + "\"\\s*:\\s*(\\d{1,11})\\b");
                if (m.Success) r.AppendLine(Lingua.T(c[1], c[2]) + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToLocalTime().ToString("f", Lingua.Cultura));
            }
            return r + Lingua.T("La firma non è verificata: questi dati potrebbero essere falsi.", "The signature is not verified: this data could be fake.");
        }

        public static string Dns(string nome)
        {
            nome = nome.Trim();
            if (nome.Contains("://")) nome = Link.Leggi(nome).DnsSafeHost;
            if (nome == "" || nome.Any(char.IsWhiteSpace)) throw new FormatException(Lingua.T("Scrivi il nome di un sito, per esempio example.com.", "Enter a site name, such as example.com."));
            return string.Join(Environment.NewLine, System.Net.Dns.GetHostAddresses(nome).Select(a => a.ToString()));
        }

        public static string Password(int lunghezza)
        {
            const string segni = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!#%+-=?@_"; // senza caratteri che si confondono
            using (RNGCryptoServiceProvider g = new RNGCryptoServiceProvider())
            {
                byte[] b = new byte[1];
                while (true)
                {
                    StringBuilder r = new StringBuilder();
                    while (r.Length < lunghezza)
                    {
                        g.GetBytes(b);
                        if (b[0] < 256 - 256 % segni.Length) r.Append(segni[b[0] % segni.Length]); // stessa probabilità per tutti
                    }
                    string p = r.ToString();
                    if (p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit) && p.Any(c => !char.IsLetterOrDigit(c))) return p;
                }
            }
        }

        public static string FormattaJson(string s) { return new Json(s).Formatta(); }

        // Controlla e impagina senza cambiare numeri e testi.
        class Json
        {
            readonly string t; int p; readonly StringBuilder o = new StringBuilder();
            public Json(string t) { this.t = t; }
            public string Formatta() { Valore(0); Salta(); if (p < t.Length) throw Errore(); return o.ToString(); }
            Exception Errore() { return new FormatException(Lingua.T("JSON non valido alla riga ", "Invalid JSON at line ") + (t.Take(p).Count(c => c == '\n') + 1) + Lingua.T(", carattere ", ", character ") + (p - (p == 0 ? -1 : t.LastIndexOf('\n', Math.Min(p, t.Length) - 1))) + "."); }
            void Salta() { while (p < t.Length && " \t\r\n\uFEFF".IndexOf(t[p]) >= 0) p++; }
            void ACapo(int livello) { o.Append(Environment.NewLine).Append(' ', livello * 2); }
            void Prendi(string modello)
            {
                Match m = new Regex(@"\G(?:" + modello + ")").Match(t, p);
                if (!m.Success) throw Errore();
                o.Append(m.Value);
                p += m.Length;
            }
            void Stringa() { Prendi("\"(?:[^\"\\\\\\x00-\\x1F]|\\\\(?:[\"\\\\/bfnrt]|u[0-9a-fA-F]{4}))*\""); }
            void Valore(int livello)
            {
                Salta();
                if (p >= t.Length || livello > 200) throw Errore();
                char c = t[p];
                if (c == '"') { Stringa(); return; }
                if (c != '{' && c != '[') { Prendi(@"(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)(?![\w.+-])"); return; }
                char fine = c == '{' ? '}' : ']';
                o.Append(c); p++; Salta();
                if (p < t.Length && t[p] == fine) { o.Append(fine); p++; return; }
                while (true)
                {
                    ACapo(livello + 1);
                    if (c == '{')
                    {
                        Salta(); Stringa(); Salta();
                        if (p >= t.Length || t[p] != ':') throw Errore();
                        p++; o.Append(": ");
                    }
                    Valore(livello + 1);
                    Salta();
                    if (p >= t.Length) throw Errore();
                    if (t[p] == ',') { o.Append(','); p++; continue; }
                    if (t[p] != fine) throw Errore();
                    p++; ACapo(livello); o.Append(fine);
                    return;
                }
            }
        }
    }
}
