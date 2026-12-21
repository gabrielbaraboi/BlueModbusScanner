namespace ModbusScanner
{
    // Generat din manualul PDF de /tmp/claude-0/manual_pages.py la împachetare: pagina fiecărei secțiuni.
    static class ManualPages
    {
        static readonly int[] Pages = { 1, 5, 6, 19, 21, 23, 24, 27, 28, 30, 30, 31 };
        public static int SectionFor(int tab) { return tab >= 0 && tab <= 8 ? tab + 3 : 1; }
        public static int PageFor(int tab) { return Pages[SectionFor(tab) - 1]; }
    }
}
