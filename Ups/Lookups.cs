using System.Collections.Generic;

namespace MaxiCodeDecoder.Ups;

public static class Services
{
    // UPS class-of-service values as seen in the MaxiCode primary message (best-effort list based on UPS service codes)
    private static readonly Dictionary<string, string> Map = new()
    {
        ["001"] = "UPS Next Day Air",
        ["002"] = "UPS 2nd Day Air",
        ["003"] = "UPS Ground",
        ["007"] = "UPS Worldwide Express",
        ["008"] = "UPS Worldwide Expedited",
        ["011"] = "UPS Standard",
        ["012"] = "UPS 3 Day Select",
        ["013"] = "UPS Next Day Air Saver",
        ["014"] = "UPS Next Day Air Early",
        ["054"] = "UPS Worldwide Express Plus",
        ["059"] = "UPS 2nd Day Air A.M.",
        ["065"] = "UPS Worldwide Saver",
        ["068"] = "UPS Standard (seen on EU labels)",
        ["091"] = "UPS Standard (seen on EU labels)",
        ["070"] = "UPS Access Point Economy",
        ["071"] = "UPS Worldwide Express Freight Midday",
        ["072"] = "UPS Worldwide Economy DDP",
        ["074"] = "UPS Express 12:00",
        ["096"] = "UPS Worldwide Express Freight",
    };

    public static IReadOnlyDictionary<string, string> All => Map;

    public static string Name(string code) => Map.TryGetValue(code, out var n) ? $"{code} = {n}" : $"{code} (unknown class of service)";
}

public static class Countries
{
    private static readonly Dictionary<string, string> Map = new()
    {
        ["840"] = "United States", ["124"] = "Canada", ["484"] = "Mexico", ["630"] = "Puerto Rico",
        ["276"] = "Germany", ["250"] = "France", ["826"] = "United Kingdom", ["380"] = "Italy", ["724"] = "Spain",
        ["528"] = "Netherlands", ["056"] = "Belgium", ["442"] = "Luxembourg", ["040"] = "Austria", ["756"] = "Switzerland",
        ["616"] = "Poland", ["203"] = "Czechia", ["703"] = "Slovakia", ["348"] = "Hungary", ["642"] = "Romania",
        ["100"] = "Bulgaria", ["191"] = "Croatia", ["705"] = "Slovenia", ["688"] = "Serbia", ["300"] = "Greece",
        ["196"] = "Cyprus", ["470"] = "Malta", ["620"] = "Portugal", ["372"] = "Ireland", ["752"] = "Sweden",
        ["578"] = "Norway", ["208"] = "Denmark", ["246"] = "Finland", ["352"] = "Iceland", ["233"] = "Estonia",
        ["428"] = "Latvia", ["440"] = "Lithuania", ["804"] = "Ukraine", ["112"] = "Belarus", ["643"] = "Russia",
        ["792"] = "Türkiye", ["376"] = "Israel", ["784"] = "United Arab Emirates", ["682"] = "Saudi Arabia",
        ["634"] = "Qatar", ["414"] = "Kuwait", ["048"] = "Bahrain", ["512"] = "Oman", ["400"] = "Jordan",
        ["422"] = "Lebanon", ["818"] = "Egypt", ["504"] = "Morocco", ["788"] = "Tunisia", ["012"] = "Algeria",
        ["566"] = "Nigeria", ["404"] = "Kenya", ["710"] = "South Africa", ["156"] = "China", ["344"] = "Hong Kong",
        ["446"] = "Macao", ["158"] = "Taiwan", ["392"] = "Japan", ["410"] = "South Korea", ["702"] = "Singapore",
        ["458"] = "Malaysia", ["764"] = "Thailand", ["704"] = "Viet Nam", ["360"] = "Indonesia", ["608"] = "Philippines",
        ["356"] = "India", ["586"] = "Pakistan", ["050"] = "Bangladesh", ["144"] = "Sri Lanka", ["398"] = "Kazakhstan",
        ["036"] = "Australia", ["554"] = "New Zealand", ["076"] = "Brazil", ["032"] = "Argentina", ["152"] = "Chile",
        ["170"] = "Colombia", ["604"] = "Peru", ["218"] = "Ecuador", ["858"] = "Uruguay", ["600"] = "Paraguay",
        ["068"] = "Bolivia", ["862"] = "Venezuela", ["188"] = "Costa Rica", ["591"] = "Panama", ["320"] = "Guatemala",
        ["214"] = "Dominican Republic", ["388"] = "Jamaica", ["780"] = "Trinidad and Tobago",
    };

    public static IReadOnlyDictionary<string, string> All => Map;

    public static string Name(string code) => Map.TryGetValue(code, out var n) ? $"{code} = {n}" : $"{code}";
}
