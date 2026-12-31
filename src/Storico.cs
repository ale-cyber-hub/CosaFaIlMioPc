// Cronologia salvata solo su questo PC, in un file di testo leggibile.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Reflection;
    using System.Text;

    /// <summary>A chi appartengono gli indirizzi, da un elenco incluso nel progetto: nessuna richiesta in rete.</summary>
    public class Intervalli
    {
        readonly Dictionary<int, Dictionary<string, string>> perLunghezza = new Dictionary<int, Dictionary<string, string>>();
        int[] lunghezze = new int[0]; // dalla più precisa alla più ampia

        /// <param name="file">null: l'elenco è dentro l'exe portatile.</param>
        public static Intervalli Leggi(string file)
        {
            Intervalli r = new Intervalli();
            using (Stream s = file == null ? Assembly.GetExecutingAssembly().GetManifestResourceStream("intervalli.txt") : File.OpenRead(file))
            using (StreamReader l = new StreamReader(s, Encoding.UTF8))
            for (string riga = l.ReadLine(); riga != null; riga = l.ReadLine())
            {
                string[] v = riga.Split('\t');
                if (v.Length == 2 && !riga.StartsWith("#", StringComparison.Ordinal)) r.Aggiungi(v[0], v[1]);
            }
            return r;
        }

        public void Aggiungi(string cidr, string nome)
        {
            string[] v = cidr.Split('/');
            int bit = int.Parse(v[1], CultureInfo.InvariantCulture);
            Dictionary<string, string> d;
            if (!perLunghezza.TryGetValue(bit, out d))
            {
                perLunghezza[bit] = d = new Dictionary<string, string>();
                lunghezze = perLunghezza.Keys.OrderByDescending(x => x).ToArray();
            }
            d[Chiave(IPAddress.Parse(v[0]).GetAddressBytes(), bit)] = nome;
        }

        public string Trova(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            foreach (int bit in lunghezze)
            {
                string nome;
                if (bit <= b.Length * 8 && perLunghezza[bit].TryGetValue(Chiave(b, bit), out nome)) return nome;
            }
            return null;
        }

        static string Chiave(byte[] b, int bit)
        {
            byte[] m = new byte[b.Length];
            for (int i = 0; i < b.Length && i * 8 < bit; i++)
                m[i] = (byte)(b[i] & (bit - i * 8 >= 8 ? 255 : 255 << (8 - (bit - i * 8))));
            return Convert.ToBase64String(m);
        }
    }

    public class Storico
    {
        public const int GiorniConservati = 30;
        const int GiorniProgrammi = 180, GiorniNomi = 7;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        class Voce { public DateTime Giorno; public string Chiave; public Destinazione D; }
        class Noto { public Identita Id; public DateTime Prima, Ultima; }

        readonly Dictionary<string, Voce> voci = new Dictionary<string, Voce>();
        readonly Dictionary<string, Noto> programmi = new Dictionary<string, Noto>();
        readonly Dictionary<string, KeyValuePair<string, DateTime>> nomi = new Dictionary<string, KeyValuePair<string, DateTime>>();
        readonly string cartella;
        bool cambiata;

        public DateTime Inizio { get; private set; }
        public string File { get { return Path.Combine(cartella, "cronologia.tsv"); } }

        public Storico(string cartella, DateTime ora)
        {
            this.cartella = cartella;
            Inizio = ora;
            if (System.IO.File.Exists(File))
                foreach (string riga in System.IO.File.ReadAllLines(File, Encoding.UTF8))
                {
                    try { LeggiRiga(riga.Split('\t'), ora); }
                    catch (FormatException) { }          // una riga rovinata non fa perdere le altre
                    catch (IndexOutOfRangeException) { }
                    catch (OverflowException) { }
                }
        }

        void LeggiRiga(string[] v, DateTime ora)
        {
            if (v[0] == "I") Inizio = Data(v[1]);
            else if (v[0] == "P")
            {
                Noto n = new Noto { Id = new Identita { Chiave = v[1], Nome = v[2], File = v[3], Percorso = v[4] == "" ? null : v[4] }, Prima = Data(v[5]), Ultima = Data(v[6]) };
                if (n.Ultima > ora.AddDays(-GiorniProgrammi)) programmi[v[1]] = n;
            }
            else if (v[0] == "N")
            {
                DateTime g = Data(v[3]);
                if (g > ora.AddDays(-GiorniNomi)) nomi[v[1]] = new KeyValuePair<string, DateTime>(v[2], g);
            }
            else if (v[0] == "G")
            {
                Voce x = new Voce
                {
                    Giorno = Data(v[1]), Chiave = v[2],
                    D = new Destinazione
                    {
                        Nome = v[3] == "" ? null : v[3], Indirizzo = v[4], Gestore = v[5] == "" ? null : v[5], Locale = v[6] == "1",
                        Connessioni = int.Parse(v[7], Inv), Inviati = long.Parse(v[8], Inv), Ricevuti = long.Parse(v[9], Inv)
                    }
                };
                if (x.Giorno > ora.Date.AddDays(-GiorniConservati)) voci[Chiave(x.Giorno, x.Chiave, x.D)] = x;
            }
        }

        static string Chiave(DateTime g, string programma, Destinazione d) { return g.ToString("yyyyMMdd", Inv) + "|" + programma + "|" + (d.Locale ? "L|" : "") + (d.Nome ?? d.Indirizzo); }
        static DateTime Data(string s) { return DateTime.ParseExact(s, "s", Inv); }

        /// <summary>true se il programma non era mai stato visto e la cronologia ha almeno un giorno.</summary>
        public bool Aggiungi(DateTime ora, Identita id, Destinazione d, int connessioni, long inviati, long ricevuti, bool nomeFresco)
        {
            cambiata = true;
            string k = Chiave(ora.Date, id.Chiave, d);
            Voce v;
            if (!voci.TryGetValue(k, out v))
                voci[k] = v = new Voce { Giorno = ora.Date, Chiave = id.Chiave, D = new Destinazione { Nome = d.Nome, Indirizzo = d.Indirizzo, Gestore = d.Gestore, Locale = d.Locale } };
            v.D.Connessioni += connessioni;
            v.D.Inviati += inviati;
            v.D.Ricevuti += ricevuti;
            if (d.Nome != null && !d.Locale && nomeFresco) nomi[d.Indirizzo] = new KeyValuePair<string, DateTime>(d.Nome, ora);

            Noto n;
            if (programmi.TryGetValue(id.Chiave, out n)) { n.Ultima = ora; n.Id = id; return false; }
            if (d.Locale) return false; // conta il primo collegamento a internet
            programmi[id.Chiave] = new Noto { Id = id, Prima = ora, Ultima = ora };
            return id.Chiave != "?" && ora - Inizio >= TimeSpan.FromDays(1);
        }

        public DateTime? PrimaVolta(string chiave)
        {
            Noto n;
            return programmi.TryGetValue(chiave, out n) ? n.Prima : (DateTime?)null;
        }

        public List<EventoDns> NomiRicordati()
        {
            List<EventoDns> r = new List<EventoDns>();
            foreach (KeyValuePair<string, KeyValuePair<string, DateTime>> n in nomi)
            {
                IPAddress ip;
                if (!IPAddress.TryParse(n.Key, out ip)) continue;
                EventoDns e = new EventoDns { Nome = n.Value.Key };
                e.Indirizzi.Add(ip);
                r.Add(e);
            }
            return r;
        }

        /// <param name="giorni">1 = solo oggi.</param>
        public List<Programma> Periodo(DateTime ora, int giorni)
        {
            return voci.Values.Where(v => v.Giorno > ora.Date.AddDays(-giorni)).GroupBy(v => v.Chiave).Select(g =>
            {
                Noto n;
                return new Programma
                {
                    Id = programmi.TryGetValue(g.Key, out n) ? n.Id : new Identita { Chiave = g.Key, Nome = Path.GetFileNameWithoutExtension(g.Key), File = Path.GetFileName(g.Key) },
                    Connessioni = g.Sum(v => v.D.Connessioni), Inviati = g.Sum(v => v.D.Inviati), Ricevuti = g.Sum(v => v.D.Ricevuti),
                    Destinazioni = g.GroupBy(v => v.D.Etichetta).Select(d => new Destinazione
                    {
                        Nome = d.First().D.Nome, Indirizzo = d.First().D.Indirizzo, Gestore = d.First().D.Gestore, Locale = d.First().D.Locale,
                        Connessioni = d.Sum(v => v.D.Connessioni), Inviati = d.Sum(v => v.D.Inviati), Ricevuti = d.Sum(v => v.D.Ricevuti)
                    }).OrderByDescending(d => d.Inviati + d.Ricevuti).ThenByDescending(d => d.Connessioni).ToList()
                };
            }).OrderByDescending(p => p.Inviati + p.Ricevuti).ThenByDescending(p => p.Connessioni).ThenBy(p => p.Id.Nome).ToList();
        }

        public void Salva()
        {
            if (!cambiata) return;
            Directory.CreateDirectory(cartella);
            string nuovo = File + ".nuovo";
            using (StreamWriter w = new StreamWriter(nuovo, false, new UTF8Encoding(false)))
            {
                Riga(w, "I", Inizio);
                foreach (Noto n in programmi.Values) Riga(w, "P", n.Id.Chiave, n.Id.Nome, n.Id.File, n.Id.Percorso, n.Prima, n.Ultima);
                foreach (KeyValuePair<string, KeyValuePair<string, DateTime>> n in nomi) Riga(w, "N", n.Key, n.Value.Key, n.Value.Value);
                foreach (Voce v in voci.Values)
                    Riga(w, "G", v.Giorno, v.Chiave, v.D.Nome, v.D.Indirizzo, v.D.Gestore, v.D.Locale ? 1 : 0, v.D.Connessioni, v.D.Inviati, v.D.Ricevuti);
            }
            // Il file precedente resta intatto finché il nuovo non è completo.
            if (System.IO.File.Exists(File)) System.IO.File.Replace(nuovo, File, null);
            else System.IO.File.Move(nuovo, File);
            cambiata = false;
        }

        static void Riga(StreamWriter w, params object[] v)
        {
            w.WriteLine(string.Join("\t", v.Select(x =>
                x is DateTime ? ((DateTime)x).ToString("s", Inv) : Convert.ToString(x, Inv).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))));
        }

        public void Cancella(DateTime ora)
        {
            System.IO.File.Delete(File + ".nuovo");
            System.IO.File.Delete(File);
            voci.Clear();
            programmi.Clear();
            nomi.Clear();
            Inizio = ora;
            cambiata = false;
        }

        /// <summary>"it", "en" oppure null se l'utente non ha scelto.</summary>
        public string LinguaScelta
        {
            get
            {
                string f = Path.Combine(cartella, "lingua");
                return System.IO.File.Exists(f) ? System.IO.File.ReadAllText(f).Trim() : null;
            }
            set
            {
                Directory.CreateDirectory(cartella);
                System.IO.File.WriteAllText(Path.Combine(cartella, "lingua"), value);
            }
        }

        /// <summary>Scelta dell'utente, ricordata con un file vuoto.</summary>
        public bool Conserva
        {
            get { return !System.IO.File.Exists(Path.Combine(cartella, "non-conservare")); }
            set
            {
                string f = Path.Combine(cartella, "non-conservare");
                if (value) { if (System.IO.File.Exists(f)) System.IO.File.Delete(f); return; }
                Directory.CreateDirectory(cartella);
                System.IO.File.WriteAllText(f, "");
            }
        }
    }
}
