namespace ModbusScanner
{
    // Generated from the PDF manual: the page of each section.
    static class ManualPages
    {
        static readonly int[] Pages = { 1, 5, 6, 21, 23, 25, 26, 29, 30, 32, 33, 34 };
        public static int SectionFor(int tab) { return tab >= 0 && tab <= 8 ? tab + 3 : 1; }
        public static int PageFor(int tab) { return Pages[SectionFor(tab) - 1]; }
    }
}
