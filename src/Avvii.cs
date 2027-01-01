// Programmi che partono con Windows: solo lettura, l'app non modifica nulla.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Management;
    using System.Runtime.InteropServices;
    using Microsoft.Win32;

    public class Avvio
    {
        public string Nome, Comando, Azienda = "";
        public int Origine; // 0 registro, 1 cartella Avvio, 2 attività pianificata, 3 servizio
        public bool Spento, Nuovo;
        public string Chiave { get { return Origine + "|" + Nome.ToLowerInvariant() + "|" + Processi.ChiaveStabile(Comando); } }
    }

    public static class LettoreAvvii
    {
        public static string NomeOrigine(int o)
        {
            return Lingua.T("Registro|Cartella Avvio|Attività pianificata|Servizio", "Registry|Startup folder|Scheduled task|Service").Split('|')[o];
        }

        /// <param name="incompleto">true se una fonte non si è potuta leggere.</param>
        public static List<Avvio> Leggi(out bool incompleto)
        {
            List<Avvio> r = new List<Avvio>();
            incompleto = false;
            foreach (Action<List<Avvio>> fonte in new Action<List<Avvio>>[] { Registro, Cartelle, Attivita, Servizi })
            {
                try { fonte(r); }
                catch (Exception) { incompleto = true; } // una fonte illeggibile non nasconde le altre
            }
            foreach (Avvio a in r) a.Azienda = Azienda(a.Comando);
            return r.GroupBy(a => a.Chiave).Select(g => g.First()).OrderBy(a => a.Origine).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void Registro(List<Avvio> r)
        {
            foreach (RegistryHive h in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (RegistryView v in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    using (RegistryKey radice = RegistryKey.OpenBaseKey(h, v))
                    {
                        if (h == RegistryHive.CurrentUser && v == RegistryView.Registry32) continue; // è la stessa chiave
                        foreach (string nome in new[] { "Run", "RunOnce" })
                            using (RegistryKey k = radice.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\" + nome))
                            {
                                if (k == null) continue;
                                foreach (string n in k.GetValueNames())
                                {
                                    string c = Convert.ToString(k.GetValue(n));
                                    if (c != "") r.Add(new Avvio { Nome = n == "" ? "(senza nome)" : n, Comando = c, Spento = Disattivato(h, v == RegistryView.Registry32 ? "Run32" : "Run", n) });
                                }
                            }
                    }
        }

        // Ciò che si spegne da Gestione attività resta al suo posto, ma è segnato qui.
        static bool Disattivato(RegistryHive h, string gruppo, string nome)
        {
            using (RegistryKey radice = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
            using (RegistryKey k = radice.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + gruppo))
            {
                byte[] b = k == null ? null : k.GetValue(nome) as byte[];
                return b != null && b.Length > 0 && (b[0] & 1) == 1;
            }
        }

        static void Cartelle(List<Avvio> r)
        {
            foreach (bool comune in new[] { false, true })
            {
                string c = Environment.GetFolderPath(comune ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);
                if (!Directory.Exists(c)) continue;
                foreach (string f in Directory.GetFiles(c))
                {
                    string n = Path.GetFileName(f);
                    if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    r.Add(new Avvio { Origine = 1, Nome = Path.GetFileNameWithoutExtension(f), Comando = f, Spento = Disattivato(comune ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, "StartupFolder", n) });
                }
            }
        }

        static void Attivita(List<Avvio> r)
        {
            dynamic servizio = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            try
            {
                servizio.Connect();
                Attivita(servizio.GetFolder("\\"), r);
            }
            finally { Marshal.FinalReleaseComObject(servizio); }
        }

        static void Attivita(dynamic cartella, List<Avvio> r)
        {
            foreach (dynamic a in cartella.GetTasks(1))
            {
                bool parte = false;
                string comando = null;
                foreach (dynamic t in a.Definition.Triggers) if ((int)t.Type == 8 || (int)t.Type == 9) parte = true; // accensione o accesso
                if (!parte) continue;
                foreach (dynamic z in a.Definition.Actions) if ((int)z.Type == 0 && comando == null) comando = ((string)z.Path + " " + (string)z.Arguments).Trim();
                r.Add(new Avvio { Origine = 2, Nome = (string)a.Path, Comando = comando ?? Lingua.T("(componente di Windows)", "(Windows component)"), Spento = !(bool)a.Enabled });
            }
            foreach (dynamic c in cartella.GetFolders(0)) Attivita(c, r);
        }

        static void Servizi(List<Avvio> r)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DisplayName, Name, PathName FROM Win32_Service WHERE StartMode = 'Auto'"))
            using (ManagementObjectCollection v = s.Get())
                foreach (ManagementBaseObject o in v)
                    r.Add(new Avvio { Origine = 3, Nome = Convert.ToString(o["DisplayName"] ?? o["Name"]), Comando = Convert.ToString(o["PathName"]) });
        }

        public static string FileDi(string comando)
        {
            string c = Environment.ExpandEnvironmentVariables(comando).Trim();
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int f = c.IndexOf('"', 1);
                return f > 1 ? c.Substring(1, f - 1) : c.Trim('"');
            }
            int e = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return e > 0 ? c.Substring(0, e + 4) : c;
        }

        static string Azienda(string comando)
        {
            try
            {
                string f = FileDi(comando);
                if (!Path.IsPathRooted(f)) f = Path.Combine(Environment.SystemDirectory, f);
                return File.Exists(f) ? (FileVersionInfo.GetVersionInfo(f).CompanyName ?? "").Trim() : "";
            }
            catch (Exception) { return ""; } // percorso non valido: l'azienda resta vuota
        }
    }

    public class ArchivioAvvii
    {
        readonly string file;
        readonly HashSet<string> noti = new HashSet<string>(), nuovi = new HashSet<string>();
        bool esiste;

        public ArchivioAvvii(string cartella)
        {
            file = Path.Combine(cartella, "avvii.tsv");
            esiste = File.Exists(file);
            foreach (string[] v in Dati.LeggiTabella(file)) noti.Add(v[0]);
        }

        /// <summary>Segna e restituisce gli elementi comparsi dall'ultimo controllo. Il primo controllo fa solo da base.</summary>
        public List<Avvio> Confronta(List<Avvio> ora)
        {
            List<Avvio> r = new List<Avvio>();
            foreach (Avvio a in ora)
            {
                string k = a.Chiave.Replace('\t', ' ');
                if (noti.Add(k) && esiste) { nuovi.Add(k); r.Add(a); }
                a.Nuovo = nuovi.Contains(k);
            }
            if (r.Count > 0 || !esiste) Dati.ScriviTabella(file, noti.Select(k => new[] { k }));
            esiste = true;
            return r;
        }
    }
}
