// Italiano e inglese. Ogni testo sta accanto alla sua traduzione, nel punto in cui è usato.
namespace CosaFaIlMioPc
{
    using System.Globalization;

    public static class Lingua
    {
        public static volatile bool Inglese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "it";

        public static string T(string italiano, string inglese) { return Inglese ? inglese : italiano; }

        public static CultureInfo Cultura { get { return CultureInfo.GetCultureInfo(Inglese ? "en-US" : "it-IT"); } }

        // Testi salvati in italiano nella cronologia e nell'elenco delle aziende: si traducono solo per mostrarli.
        static readonly string[,] Salvati =
        {
            { "(ospita servizi di altri)", "(hosts other services)" }, { "(aggiornamenti)", "(updates)" }, { "(pubblicità)", "(ads)" },
            { "(statistiche)", "(analytics)" }, { "(prova di connessione)", "(connection test)" }, { "(rete di distribuzione)", "(delivery network)" },
            { "Servizi di Windows", "Windows services" }, { "Windows (sistema)", "Windows (system)" }, { "Programmi non identificati", "Unidentified programs" }
        };

        public static string Mostra(string salvato)
        {
            if (!Inglese || salvato == null) return salvato;
            for (int i = 0; i < Salvati.GetLength(0); i++) salvato = salvato.Replace(Salvati[i, 0], Salvati[i, 1]);
            return salvato;
        }
    }
}
