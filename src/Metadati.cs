// Dati nascosti in foto e documenti. Si scrive sempre una copia: l'originale non viene toccato.
namespace CosaFaIlMioPc
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;

    public static class Metadati
    {
        public static string Filtro { get { return Lingua.T("Foto e documenti", "Photos and documents") + "|*.jpg;*.jpeg;*.png;*.docx;*.xlsx;*.pptx"; } }

        /// <summary>Cosa contiene il file, in parole semplici. Elenco vuoto = nulla di riconosciuto.</summary>
        public static List<string> Leggi(string percorso)
        {
            byte[] d = File.ReadAllBytes(percorso);
            List<string> r = new List<string>();
            if (Jpeg(d)) foreach (Blocco b in BlocchiJpeg(d)) Descrivi(d, b, r);
            else if (Png(d))
            {
                foreach (Blocco b in BlocchiPng(d))
                    if (b.Nome == "eXIf") Exif(d, b.Inizio + 8, b.Lunghezza - 12, r);
                    else if (!Tenuto(b.Nome)) r.Add(Lingua.T("Testo o data nascosti (", "Hidden text or date (") + b.Nome + ")");
            }
            else Office(d, r);
            return r.Distinct().ToList();
        }

        /// <summary>Crea la copia pulita accanto all'originale e ne restituisce il percorso.</summary>
        public static string Pulisci(string percorso)
        {
            byte[] d = File.ReadAllBytes(percorso);
            byte[] p = Jpeg(d) ? PulisciJpeg(d) : Png(d) ? PulisciPng(d) : PulisciOffice(d);
            string baseNome = Path.Combine(Path.GetDirectoryName(percorso), Path.GetFileNameWithoutExtension(percorso) + Lingua.T(" (pulito", " (clean"));
            for (int i = 1; ; i++)
            {
                string f = baseNome + (i == 1 ? "" : " " + i) + ")" + Path.GetExtension(percorso);
                if (File.Exists(f)) continue;
                using (FileStream s = new FileStream(f, FileMode.CreateNew)) s.Write(p, 0, p.Length);
                return f;
            }
        }

        class Blocco { public string Nome; public int Marca, Inizio, Lunghezza; }

        static Exception Rovinato() { return new InvalidDataException(Lingua.T("Il file è incompleto o di un tipo che non so leggere.", "The file is incomplete or of a type I can't read.")); }
        static bool Jpeg(byte[] d) { return d.Length > 4 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF; }
        static bool Png(byte[] d) { return d.Length > 20 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G'; }
        static bool Inizia(byte[] d, int p, string s) { return p + s.Length <= d.Length && Encoding.ASCII.GetString(d, p, s.Length) == s; }

        // ---- JPEG: si copiano i dati dell'immagine così come sono, senza ricomprimere.
        static List<Blocco> BlocchiJpeg(byte[] d)
        {
            List<Blocco> r = new List<Blocco>();
            int p = 2;
            while (true)
            {
                if (p + 2 > d.Length || d[p] != 0xFF) throw Rovinato();
                while (p + 1 < d.Length && d[p + 1] == 0xFF) p++; // riempimento
                if (p + 2 > d.Length) throw Rovinato();
                int m = d[p + 1];
                if (m == 0xD9) { r.Add(new Blocco { Marca = m, Inizio = p, Lunghezza = 2 }); break; }
                if (p + 4 > d.Length) throw Rovinato();
                int n = 2 + (d[p + 2] << 8 | d[p + 3]);
                if (n < 4 || p + n > d.Length) throw Rovinato();
                if (m == 0xDA) // dopo l'intestazione viene l'immagine, fino al prossimo marcatore vero
                {
                    int q = p + n;
                    while (q + 1 < d.Length && !(d[q] == 0xFF && d[q + 1] != 0 && d[q + 1] != 0xFF && (d[q + 1] < 0xD0 || d[q + 1] > 0xD7))) q++;
                    if (q + 1 >= d.Length) throw Rovinato();
                    n = q - p;
                }
                r.Add(new Blocco { Marca = m, Inizio = p, Lunghezza = n });
                p += n;
            }
            if (p + 2 < d.Length) r.Add(new Blocco { Marca = -1, Inizio = p + 2, Lunghezza = d.Length - p - 2 });
            return r;
        }

        static bool Tenuto(byte[] d, Blocco b)
        {
            if (b.Marca == -1 || b.Marca == 0xFE) return false;
            if (b.Marca < 0xE0 || b.Marca > 0xEF) return true;
            return (b.Marca == 0xE0 && Inizia(d, b.Inizio + 4, "JFIF")) || (b.Marca == 0xE2 && Inizia(d, b.Inizio + 4, "ICC_PROFILE")) || (b.Marca == 0xEE && Inizia(d, b.Inizio + 4, "Adobe"));
        }

        static void Descrivi(byte[] d, Blocco b, List<string> r)
        {
            if (Tenuto(d, b)) return;
            if (b.Marca == 0xE1 && Inizia(d, b.Inizio + 4, "Exif\0\0")) Exif(d, b.Inizio + 10, b.Lunghezza - 10, r);
            else if (b.Marca == 0xFE) r.Add(Lingua.T("Commento nascosto", "Hidden comment"));
            else if (b.Marca == -1) r.Add(Lingua.T("Dati aggiunti dopo la foto, per esempio un breve video", "Data added after the photo, such as a short video"));
            else r.Add(Lingua.T("Informazioni aggiunte da programmi di fotoritocco o dal telefono", "Information added by editing software or the phone"));
        }

        static byte[] PulisciJpeg(byte[] d)
        {
            List<Blocco> blocchi = BlocchiJpeg(d);
            int verso = 1;
            foreach (Blocco b in blocchi)
                if (b.Marca == 0xE1 && Inizia(d, b.Inizio + 4, "Exif\0\0")) verso = new Tiff(d, b.Inizio + 10, b.Lunghezza - 10).Verso();
            using (MemoryStream m = new MemoryStream())
            {
                m.Write(d, 0, 2);
                bool messo = verso < 2 || verso > 8;
                foreach (Blocco b in blocchi)
                {
                    if (!messo && b.Marca != 0xE0)
                    {
                        // Si conserva solo il verso, altrimenti la foto apparirebbe ruotata.
                        byte[] e = { 0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)verso, 0, 0, 0, 0, 0, 0 };
                        m.Write(e, 0, e.Length);
                        messo = true;
                    }
                    if (Tenuto(d, b)) m.Write(d, b.Inizio, b.Lunghezza);
                }
                return m.ToArray();
            }
        }

        // ---- PNG
        static List<Blocco> BlocchiPng(byte[] d)
        {
            List<Blocco> r = new List<Blocco>();
            for (int p = 8; ;)
            {
                if (p + 12 > d.Length) throw Rovinato();
                long n = (long)d[p] << 24 | (uint)(d[p + 1] << 16) | (uint)(d[p + 2] << 8) | d[p + 3];
                if (p + 12 + n > d.Length) throw Rovinato();
                Blocco b = new Blocco { Nome = Encoding.ASCII.GetString(d, p + 4, 4), Inizio = p, Lunghezza = (int)n + 12 };
                r.Add(b);
                if (b.Nome == "IEND") return r;
                p += b.Lunghezza;
            }
        }

        static bool Tenuto(string nomePng) { return !new[] { "tEXt", "zTXt", "iTXt", "eXIf", "tIME", "caBX" }.Contains(nomePng); }

        static byte[] PulisciPng(byte[] d)
        {
            using (MemoryStream m = new MemoryStream())
            {
                m.Write(d, 0, 8);
                foreach (Blocco b in BlocchiPng(d)) if (Tenuto(b.Nome)) m.Write(d, b.Inizio, b.Lunghezza);
                return m.ToArray();
            }
        }

        // ---- EXIF
        class Tiff
        {
            readonly byte[] d; readonly int b, n; readonly bool grande;
            public Tiff(byte[] d, int b, int n) { this.d = d; this.b = b; this.n = n; grande = n > 1 && d[b] == 'M'; }
            int Num(long p, int byteNumero)
            {
                if (p < 0 || p + byteNumero > n) return 0;
                int r = 0;
                for (int i = 0; i < byteNumero; i++) r |= d[b + p + (grande ? i : byteNumero - 1 - i)] << 8 * (byteNumero - 1 - i);
                return r;
            }
            public int Primo { get { return Num(4, 4); } }
            public int Voce(int indice, int campo) // posizione della voce, 0 se manca
            {
                if (indice <= 0) return 0;
                int quante = Num(indice, 2);
                for (int i = 0; i < quante; i++) if (Num(indice + 2 + 12L * i, 2) == campo) return indice + 2 + 12 * i;
                return 0;
            }
            public int Puntatore(int campo) { int v = Voce(Primo, campo); return v == 0 ? 0 : Num(v + 8, 4); }
            public int Verso() { int v = Voce(Primo, 0x112); return v == 0 ? 1 : Num(v + 8, 2); }
            public string Testo(int indice, int campo)
            {
                int v = Voce(indice, campo);
                if (v == 0) return "";
                int q = Num(v + 4, 4), p = q <= 4 ? v + 8 : Num(v + 8, 4);
                if (q <= 0 || q > 500 || p < 0 || (long)p + q > n) return "";
                return Encoding.ASCII.GetString(d, b + p, q).Split('\0')[0].Trim();
            }
            public double? Gradi(int indice, int campo, string negativo)
            {
                int v = Voce(indice, campo);
                if (v == 0) return null;
                int p = Num(v + 8, 4);
                double r = 0, peso = 1;
                for (int i = 0; i < 3; i++, peso /= 60)
                {
                    uint sotto = (uint)Num(p + 8L * i + 4, 4);
                    if (sotto == 0) return null;
                    r += (uint)Num(p + 8L * i, 4) / (double)sotto * peso;
                }
                return Testo(indice, campo - 1) == negativo ? -r : r;
            }
        }

        static void Exif(byte[] d, int inizio, int lunghezza, List<string> r)
        {
            Tiff t = new Tiff(d, inizio, lunghezza);
            int gps = t.Puntatore(0x8825), foto = t.Puntatore(0x8769), prima = r.Count;
            double? lat = t.Gradi(gps, 2, "S"), lon = t.Gradi(gps, 4, "W");
            if (lat != null && lon != null)
                r.Add(Lingua.T("POSIZIONE dello scatto: ", "LOCATION of the shot: ") + lat.Value.ToString("0.0000", CultureInfo.InvariantCulture) + ", " + lon.Value.ToString("0.0000", CultureInfo.InvariantCulture));
            else if (t.Voce(t.Primo, 0x8825) != 0) r.Add(Lingua.T("Sezione GPS, senza una posizione leggibile", "GPS section, without a readable location"));
            string modello = (t.Testo(t.Primo, 0x10F) + " " + t.Testo(t.Primo, 0x110)).Trim(), data = t.Testo(foto, 0x9003);
            if (data == "") data = t.Testo(t.Primo, 0x132);
            if (modello != "") r.Add(Lingua.T("Telefono o fotocamera: ", "Phone or camera: ") + modello);
            if (data != "") r.Add(Lingua.T("Data: ", "Date: ") + data);
            if (t.Testo(t.Primo, 0x13B) != "") r.Add(Lingua.T("Autore: ", "Author: ") + t.Testo(t.Primo, 0x13B));
            if (t.Testo(t.Primo, 0x131) != "") r.Add(Lingua.T("Programma: ", "Software: ") + t.Testo(t.Primo, 0x131));
            bool soloVerso = lunghezza <= 26 && t.Voce(t.Primo, 0x112) != 0;
            if (r.Count == prima && !soloVerso) r.Add(Lingua.T("Impostazioni di scatto", "Shooting settings"));
        }

        // ---- Word, Excel, PowerPoint
        static ZipArchive ApriZip(Stream s)
        {
            try
            {
                ZipArchive z = new ZipArchive(s, ZipArchiveMode.Read, true);
                if (z.GetEntry("[Content_Types].xml") != null) return z;
                z.Dispose();
            }
            catch (InvalidDataException) { }
            throw Rovinato();
        }

        static byte[] Tutto(ZipArchiveEntry e)
        {
            if (e.Length > 300L * 1024 * 1024) throw Rovinato();
            using (Stream s = e.Open())
            using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static void Office(byte[] d, List<string> r)
        {
            using (ZipArchive z = ApriZip(new MemoryStream(d)))
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    if (e.FullName == "docProps/core.xml" || e.FullName == "docProps/app.xml")
                    {
                        string x = Encoding.UTF8.GetString(Tutto(e));
                        foreach (string[] c in new[]
                        {
                            new[] { "dc:creator", "Autore: ", "Author: " }, new[] { "cp:lastModifiedBy", "Ultima modifica di: ", "Last changed by: " }, new[] { "dcterms:created", "Creato: ", "Created: " },
                            new[] { "Company", "Azienda: ", "Company: " }, new[] { "Manager", "Responsabile: ", "Manager: " }
                        })
                        {
                            Match m = Regex.Match(x, "<" + c[0] + "[^>]*>([^<]+)<");
                            if (m.Success) r.Add(Lingua.T(c[1], c[2]) + System.Net.WebUtility.HtmlDecode(m.Groups[1].Value));
                        }
                    }
                    else if (e.FullName == "docProps/custom.xml") r.Add(Lingua.T("Proprietà personalizzate", "Custom properties"));
                    else if (e.FullName.StartsWith("docProps/thumbnail", StringComparison.Ordinal)) r.Add(Lingua.T("Miniatura del documento", "Document thumbnail"));
                    else if (Immagine(e.FullName))
                    {
                        byte[] i = Tutto(e);
                        List<string> dentro = new List<string>();
                        try { if (Jpeg(i)) foreach (Blocco b in BlocchiJpeg(i)) Descrivi(i, b, dentro); }
                        catch (InvalidDataException) { } // immagine insolita: resta com'è
                        foreach (string s in dentro) r.Add(Path.GetFileName(e.FullName) + ": " + s);
                    }
                    else if (e.FullName.IndexOf("comments", StringComparison.OrdinalIgnoreCase) >= 0 && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
                        r.Add(Lingua.T("ATTENZIONE, non li tolgo: commenti con il nome di chi li ha scritti", "WARNING, I don't remove these: comments with their authors' names"));
                    else if (e.FullName == "word/document.xml" && Regex.IsMatch(Encoding.UTF8.GetString(Tutto(e)), "<w:(ins|del) "))
                        r.Add(Lingua.T("ATTENZIONE, non le tolgo: revisioni con il nome di chi le ha fatte", "WARNING, I don't remove these: tracked changes with their authors' names"));
                }
        }

        static bool Immagine(string n) { return n.Contains("/media/") && Regex.IsMatch(n, @"\.(jpe?g|png)$", RegexOptions.IgnoreCase); }

        static byte[] PulisciOffice(byte[] d)
        {
            const string testa = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n", ns = "http://schemas.openxmlformats.org/";
            using (MemoryStream uscita = new MemoryStream())
            {
                using (ZipArchive z = ApriZip(new MemoryStream(d)))
                {
                    if (z.Entries.Any(e => e.FullName.StartsWith("_xmlsignatures/", StringComparison.Ordinal)))
                        throw new InvalidDataException(Lingua.T("Il documento è firmato digitalmente: pulirlo annullerebbe la firma.", "The document is digitally signed: cleaning it would break the signature."));
                    using (ZipArchive n = new ZipArchive(uscita, ZipArchiveMode.Create, true))
                        foreach (ZipArchiveEntry e in z.Entries)
                        {
                            byte[] c = Tutto(e);
                            if (e.FullName == "docProps/core.xml") c = Encoding.UTF8.GetBytes(testa + "<cp:coreProperties xmlns:cp=\"" + ns + "package/2006/metadata/core-properties\"/>");
                            else if (e.FullName == "docProps/app.xml") c = Encoding.UTF8.GetBytes(testa + "<Properties xmlns=\"" + ns + "officeDocument/2006/extended-properties\"/>");
                            else if (e.FullName == "docProps/custom.xml") c = Encoding.UTF8.GetBytes(testa + "<Properties xmlns=\"" + ns + "officeDocument/2006/custom-properties\"/>");
                            else if (e.FullName.StartsWith("docProps/thumbnail", StringComparison.Ordinal)) continue;
                            else if (e.FullName == "_rels/.rels") c = Encoding.UTF8.GetBytes(Regex.Replace(Encoding.UTF8.GetString(c), "<Relationship [^>]*metadata/thumbnail[^>]*/>", ""));
                            else if (Immagine(e.FullName))
                            {
                                try { c = Jpeg(c) ? PulisciJpeg(c) : Png(c) ? PulisciPng(c) : c; }
                                catch (InvalidDataException) { }
                            }
                            ZipArchiveEntry x = n.CreateEntry(e.FullName, CompressionLevel.Optimal);
                            x.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                            using (Stream s = x.Open()) s.Write(c, 0, c.Length);
                        }
                }
                return uscita.ToArray();
            }
        }
    }
}
