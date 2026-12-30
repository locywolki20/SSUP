// Symbol layout tables for MaxiCode (ISO/IEC 16023).
// The module -> bit map (BitNr) and the code set tables are taken from ZXing / zxing-cpp
// (Apache License 2.0, Copyright ZXing authors / Nu-book Inc.). See NOTICE.txt.
using System;

namespace MaxiCodeDecoder.Core;

public static class MaxiTables
{
    public const int Rows = 33;
    public const int Cols = 30;

    public const int FixedLight = -1;
    public const int FixedDark = -2;
    public const int Unused = -3;

    public const int CenterRow = 16;
    public const int CenterCol = 14;

    /// <summary>Vertical distance between module rows, in units of the horizontal module pitch X.</summary>
    public const double RowStep = 0.86602540378443865;

    /// <summary>Radii (in X) of the 6 finder edges: light centre / dark / light / dark / light / dark ring.</summary>
    public static readonly double[] RingEdges = { 0.57735, 1.36188, 2.14641, 2.93094, 3.71547, 4.5 };

    /// <summary>Radii (in X) of the middle of the three dark rings (robust against ink spread).</summary>
    public static readonly double[] RingMids = { 0.969615, 2.538675, 4.107735 };

    // bit number (0..863) for each module; -1 fixed light, -2 fixed dark, -3 not a module (finder / missing)
    public static readonly int[,] BitNr =
    {
        {121,120,127,126,133,132,139,138,145,144,151,150,157,156,163,162,169,168,175,174,181,180,187,186,193,192,199,198, -2, -2},
        {123,122,129,128,135,134,141,140,147,146,153,152,159,158,165,164,171,170,177,176,183,182,189,188,195,194,201,200,816, -3},
        {125,124,131,130,137,136,143,142,149,148,155,154,161,160,167,166,173,172,179,178,185,184,191,190,197,196,203,202,818,817},
        {283,282,277,276,271,270,265,264,259,258,253,252,247,246,241,240,235,234,229,228,223,222,217,216,211,210,205,204,819, -3},
        {285,284,279,278,273,272,267,266,261,260,255,254,249,248,243,242,237,236,231,230,225,224,219,218,213,212,207,206,821,820},
        {287,286,281,280,275,274,269,268,263,262,257,256,251,250,245,244,239,238,233,232,227,226,221,220,215,214,209,208,822, -3},
        {289,288,295,294,301,300,307,306,313,312,319,318,325,324,331,330,337,336,343,342,349,348,355,354,361,360,367,366,824,823},
        {291,290,297,296,303,302,309,308,315,314,321,320,327,326,333,332,339,338,345,344,351,350,357,356,363,362,369,368,825, -3},
        {293,292,299,298,305,304,311,310,317,316,323,322,329,328,335,334,341,340,347,346,353,352,359,358,365,364,371,370,827,826},
        {409,408,403,402,397,396,391,390, 79, 78, -2, -2, 13, 12, 37, 36,  2, -1, 44, 43,109,108,385,384,379,378,373,372,828, -3},
        {411,410,405,404,399,398,393,392, 81, 80, 40, -2, 15, 14, 39, 38,  3, -1, -1, 45,111,110,387,386,381,380,375,374,830,829},
        {413,412,407,406,401,400,395,394, 83, 82, 41, -3, -3, -3, -3, -3,  5,  4, 47, 46,113,112,389,388,383,382,377,376,831, -3},
        {415,414,421,420,427,426,103,102, 55, 54, 16, -3, -3, -3, -3, -3, -3, -3, 20, 19, 85, 84,433,432,439,438,445,444,833,832},
        {417,416,423,422,429,428,105,104, 57, 56, -3, -3, -3, -3, -3, -3, -3, -3, 22, 21, 87, 86,435,434,441,440,447,446,834, -3},
        {419,418,425,424,431,430,107,106, 59, 58, -3, -3, -3, -3, -3, -3, -3, -3, -3, 23, 89, 88,437,436,443,442,449,448,836,835},
        {481,480,475,474,469,468, 48, -2, 30, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3,  0, 53, 52,463,462,457,456,451,450,837, -3},
        {483,482,477,476,471,470, 49, -1, -2, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3, -2, -1,465,464,459,458,453,452,839,838},
        {485,484,479,478,473,472, 51, 50, 31, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3,  1, -2, 42,467,466,461,460,455,454,840, -3},
        {487,486,493,492,499,498, 97, 96, 61, 60, -3, -3, -3, -3, -3, -3, -3, -3, -3, 26, 91, 90,505,504,511,510,517,516,842,841},
        {489,488,495,494,501,500, 99, 98, 63, 62, -3, -3, -3, -3, -3, -3, -3, -3, 28, 27, 93, 92,507,506,513,512,519,518,843, -3},
        {491,490,497,496,503,502,101,100, 65, 64, 17, -3, -3, -3, -3, -3, -3, -3, 18, 29, 95, 94,509,508,515,514,521,520,845,844},
        {559,558,553,552,547,546,541,540, 73, 72, 32, -3, -3, -3, -3, -3, -3, 10, 67, 66,115,114,535,534,529,528,523,522,846, -3},
        {561,560,555,554,549,548,543,542, 75, 74, -2, -1,  7,  6, 35, 34, 11, -2, 69, 68,117,116,537,536,531,530,525,524,848,847},
        {563,562,557,556,551,550,545,544, 77, 76, -2, 33,  9,  8, 25, 24, -1, -2, 71, 70,119,118,539,538,533,532,527,526,849, -3},
        {565,564,571,570,577,576,583,582,589,588,595,594,601,600,607,606,613,612,619,618,625,624,631,630,637,636,643,642,851,850},
        {567,566,573,572,579,578,585,584,591,590,597,596,603,602,609,608,615,614,621,620,627,626,633,632,639,638,645,644,852, -3},
        {569,568,575,574,581,580,587,586,593,592,599,598,605,604,611,610,617,616,623,622,629,628,635,634,641,640,647,646,854,853},
        {727,726,721,720,715,714,709,708,703,702,697,696,691,690,685,684,679,678,673,672,667,666,661,660,655,654,649,648,855, -3},
        {729,728,723,722,717,716,711,710,705,704,699,698,693,692,687,686,681,680,675,674,669,668,663,662,657,656,651,650,857,856},
        {731,730,725,724,719,718,713,712,707,706,701,700,695,694,689,688,683,682,677,676,671,670,665,664,659,658,653,652,858, -3},
        {733,732,739,738,745,744,751,750,757,756,763,762,769,768,775,774,781,780,787,786,793,792,799,798,805,804,811,810,860,859},
        {735,734,741,740,747,746,753,752,759,758,765,764,771,770,777,776,783,782,789,788,795,794,801,800,807,806,813,812,861, -3},
        {737,736,743,742,749,748,755,754,761,760,767,766,773,772,779,778,785,784,791,790,797,796,803,802,809,808,815,814,863,862},
    };

    /// <summary>Module centre in symbol units (X) relative to the finder centre (row 16, col 14). +y = down.</summary>
    public static (double X, double Y) SymbolCoord(int row, int col)
        => ((col - CenterCol) + 0.5 * (row & 1), (row - CenterRow) * RowStep);

    /// <summary>All modules that physically exist (data + fixed orientation modules).</summary>
    public static readonly (int Row, int Col)[] Modules = BuildModules();

    private static (int, int)[] BuildModules()
    {
        var list = new System.Collections.Generic.List<(int, int)>();
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                if (BitNr[r, c] != Unused) list.Add((r, c));
        return list.ToArray();
    }

    // ---- code sets (ISO/IEC 16023 Table 2) ----
    public const int SHA = 0x100, SHB = 0x101, SHC = 0x102, SHD = 0x103, SHE = 0x104;
    public const int TWSA = 0x105, TRSA = 0x106, LCHA = 0x107, LCHB = 0x108, LOCK = 0x109;
    public const int ECI = 0x10A, NS = 0x10B, PAD = 0x10C;

    public static readonly string[] SetNames = { "A", "B", "C", "D", "E" };

    public static readonly int[][] CodeSets =
    {
        new int[] { // A
            '\r', 'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L', 'M', 'N', 'O',
            'P', 'Q', 'R', 'S', 'T', 'U', 'V', 'W', 'X', 'Y', 'Z', ECI, 0x1C, 0x1D, 0x1E, NS,
            ' ', PAD, '"', '#', '$', '%', '&', '\'', '(', ')', '*', '+', ',', '-', '.', '/',
            '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ':', SHB, SHC, SHD, SHE, LCHB,
        },
        new int[] { // B
            '`', 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o',
            'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z', ECI, 0x1C, 0x1D, 0x1E, NS,
            '{', PAD, '}', '~', 0x7F, ';', '<', '=', '>', '?', '[', '\\', ']', '^', '_', ' ',
            ',', '.', '/', ':', '@', '!', '|', PAD, TWSA, TRSA, PAD, SHA, SHC, SHD, SHE, LCHA,
        },
        new int[] { // C
            0xC0, 0xC1, 0xC2, 0xC3, 0xC4, 0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xCB, 0xCC, 0xCD, 0xCE, 0xCF,
            0xD0, 0xD1, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, ECI, 0x1C, 0x1D, 0x1E, NS,
            0xDB, 0xDC, 0xDD, 0xDE, 0xDF, 0xAA, 0xAC, 0xB1, 0xB2, 0xB3, 0xB5, 0xB9, 0xBA, 0xBC, 0xBD, 0xBE,
            0x80, 0x81, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89, LCHA, 0x20, LOCK, SHD, SHE, LCHB,
        },
        new int[] { // D
            0xE0, 0xE1, 0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xEB, 0xEC, 0xED, 0xEE, 0xEF,
            0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8, 0xF9, 0xFA, ECI, 0x1C, 0x1D, 0x1E, NS,
            0xFB, 0xFC, 0xFD, 0xFE, 0xFF, 0xA1, 0xA8, 0xAB, 0xAF, 0xB0, 0xB4, 0xB7, 0xB8, 0xBB, 0xBF, 0x8A,
            0x8B, 0x8C, 0x8D, 0x8E, 0x8F, 0x90, 0x91, 0x92, 0x93, 0x94, LCHA, 0x20, SHC, LOCK, SHE, LCHB,
        },
        new int[] { // E
            0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F,
            0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, ECI, PAD, PAD, 0x1B, NS,
            0x1C, 0x1D, 0x1E, 0x1F, 0x9F, 0xA0, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7, 0xA9, 0xAD, 0xAE, 0xB6,
            0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0x9B, 0x9C, 0x9D, 0x9E, LCHA, 0x20, SHC, SHD, LOCK, LCHB,
        },
    };

    public static string FunctionName(int f) => f switch
    {
        SHA => "SHIFT A", SHB => "SHIFT B", SHC => "SHIFT C", SHD => "SHIFT D", SHE => "SHIFT E",
        TWSA => "2× SHIFT A", TRSA => "3× SHIFT A", LCHA => "LATCH A", LCHB => "LATCH B",
        LOCK => "LOCK-IN", ECI => "ECI", NS => "NUMERIC SHIFT", PAD => "PAD",
        _ => "?"
    };

    // Primary message (mode 2/3) bit positions, 1-based over the primary data codewords (bit 1 = MSB of codeword 0)
    public static readonly int[] PostCode2Bits = { 33, 34, 35, 36, 25, 26, 27, 28, 29, 30, 19, 20, 21, 22, 23, 24, 13, 14, 15, 16, 17, 18, 7, 8, 9, 10, 11, 12, 1, 2 };
    public static readonly int[] PostCode2LengthBits = { 39, 40, 41, 42, 31, 32 };
    public static readonly int[][] PostCode3Bits =
    {
        new[] { 39, 40, 41, 42, 31, 32 }, new[] { 33, 34, 35, 36, 25, 26 }, new[] { 27, 28, 29, 30, 19, 20 },
        new[] { 21, 22, 23, 24, 13, 14 }, new[] { 15, 16, 17, 18, 7, 8 }, new[] { 9, 10, 11, 12, 1, 2 },
    };
    public static readonly int[] CountryBits = { 53, 54, 43, 44, 45, 46, 47, 48, 37, 38 };
    public static readonly int[] ServiceBits = { 55, 56, 57, 58, 59, 60, 49, 50, 51, 52 };
    public static readonly int[] ModeBits = { 3, 4, 5, 6 };

    public static string ModeName(int mode) => mode switch
    {
        2 => "Mode 2 – Structured Carrier Message, numeric postal code (US)",
        3 => "Mode 3 – Structured Carrier Message, alphanumeric postal code (international)",
        4 => "Mode 4 – Standard symbol (SEC)",
        5 => "Mode 5 – Full EEC (enhanced error correction)",
        6 => "Mode 6 – Reader programming",
        _ => $"Mode {mode} – invalid"
    };

    public static string ControlName(int b) => b switch
    {
        0x00 => "NUL", 0x01 => "SOH", 0x02 => "STX", 0x03 => "ETX", 0x04 => "EOT", 0x05 => "ENQ", 0x06 => "ACK",
        0x07 => "BEL", 0x08 => "BS", 0x09 => "HT", 0x0A => "LF", 0x0B => "VT", 0x0C => "FF", 0x0D => "CR",
        0x0E => "SO", 0x0F => "SI", 0x10 => "DLE", 0x11 => "DC1", 0x12 => "DC2", 0x13 => "DC3", 0x14 => "DC4",
        0x15 => "NAK", 0x16 => "SYN", 0x17 => "ETB", 0x18 => "CAN", 0x19 => "EM", 0x1A => "SUB", 0x1B => "ESC",
        0x1C => "FS", 0x1D => "GS", 0x1E => "RS", 0x1F => "US", 0x7F => "DEL", 0xA0 => "NBSP", 0xAD => "SHY",
        _ => b >= 0x80 && b < 0xA0 ? $"C1-{b:X2}" : ""
    };

    /// <summary>Visible rendering of a character: control characters become &lt;NAME&gt;.</summary>
    public static string Visible(char ch)
    {
        string n = ControlName(ch);
        return n.Length > 0 ? $"<{n}>" : ch.ToString();
    }

    public static string Visible(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length + 16);
        foreach (char ch in s) sb.Append(Visible(ch));
        return sb.ToString();
    }

    public static bool IsControl(char ch) => ControlName(ch).Length > 0;
}
