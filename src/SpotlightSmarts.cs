// GlassDesk 3.3 - Spotlight answers things right in the list, like a Mac: unit conversions ("5 km in miles",
// "100 f to c"), the time in other cities ("time in tokyo"), dates ("days until christmas", "today"),
// color codes ("#7c9cff", "rgb(10, 20, 30)") and percentages ("15% of 80"). All of it works offline.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GlassDesk
{
    internal static class Smarts
    {
        public class Answer
        {
            public string Title, Sub, Glyph, Copy;
            public Color Swatch = Color.Empty;
        }

        public static List<Answer> For(string query, DateTime now)
        {
            var l = new List<Answer>();
            string q = (query ?? "").Trim();
            if (q.Length < 2) return l;
            try
            {
                Percent(q, l);
                Convert(q, l);
                Clock(q, now, l);
                Dates(q, now, l);
                Colors(q, l);
            }
            catch (Exception ex) { Program.Log(ex); }
            return l;
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>"1,234.5", "1.5", "1,5" (a decimal comma) and "12" all read as numbers.</summary>
        public static bool Num(string s, out double v)
        {
            s = s.Trim().Replace(" ", "").Replace("−", "-");
            if (s.Contains(",") && s.Contains(".")) s = s.Replace(",", "");
            else if (s.Contains(","))
            {
                int c = s.LastIndexOf(',');
                s = s.Length - c - 1 == 3 && s.IndexOf(',') == c && c > 0 && c <= 3 ? s.Replace(",", "") : s.Replace(',', '.');
            }
            return double.TryParse(s, NumberStyles.Float, Inv, out v);
        }

        public static string Fmt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            double a = Math.Abs(v);
            if (a != 0 && (a >= 1e12 || a < 1e-4)) return v.ToString("0.####e+0", Inv);
            if (a >= 1000) return Math.Round(v, 2).ToString("#,0.##", Inv);
            if (a >= 1) return Math.Round(v, 4).ToString("0.####", Inv);
            return Math.Round(v, 6).ToString("0.######", Inv);
        }

        // ================================================================ percentages
        static readonly Regex PctOf = new Regex(@"^(-?[\d.,]+)\s*%\s*(?:of|от|de|von|di|の)\s*(-?[\d.,]+)$", RegexOptions.IgnoreCase);
        static readonly Regex PctAdd = new Regex(@"^(-?[\d.,]+)\s*([+\-])\s*([\d.,]+)\s*%$");
        static readonly Regex PctWhat = new Regex(@"^(-?[\d.,]+)\s*(?:is what (?:percent|%) of|as a percent of|/)\s*(-?[\d.,]+)\s*(?:%|in percent|as percent)$", RegexOptions.IgnoreCase);
        static void Percent(string q, List<Answer> l)
        {
            Match m; double a, b;
            if ((m = PctOf.Match(q)).Success && Num(m.Groups[1].Value, out a) && Num(m.Groups[2].Value, out b))
                l.Add(new Answer { Title = "= " + Fmt(a / 100 * b), Sub = string.Format(Lang.L("{0}% of {1} · Enter to copy"), Fmt(a), Fmt(b)), Glyph = "%", Copy = Fmt(a / 100 * b).Replace(",", "") });
            else if ((m = PctAdd.Match(q)).Success && Num(m.Groups[1].Value, out a) && Num(m.Groups[3].Value, out b))
            {
                double r = m.Groups[2].Value == "+" ? a * (1 + b / 100) : a * (1 - b / 100);
                l.Add(new Answer { Title = "= " + Fmt(r), Sub = string.Format(Lang.L("{0} {1} {2}% · Enter to copy"), Fmt(a), m.Groups[2].Value, Fmt(b)), Glyph = "%", Copy = Fmt(r).Replace(",", "") });
            }
            else if ((m = PctWhat.Match(q)).Success && Num(m.Groups[1].Value, out a) && Num(m.Groups[2].Value, out b) && b != 0)
                l.Add(new Answer { Title = "= " + Fmt(a / b * 100) + "%", Sub = Lang.L("Enter to copy"), Glyph = "%", Copy = Fmt(a / b * 100) + "%" });
        }

        // ================================================================ unit conversions
        class Unit { public string Kind, Name; public double F; public string[] Alias; public string Partner; }
        static readonly List<Unit> Units = new List<Unit>();
        static void U(string kind, string name, double f, string partner, params string[] alias) { Units.Add(new Unit { Kind = kind, Name = name, F = f, Partner = partner, Alias = alias }); }
        static Smarts()
        {
            // length (meters)
            U("Length", "mm", 0.001, "in", "millimeter", "millimeters", "millimetre", "millimetres");
            U("Length", "cm", 0.01, "in", "centimeter", "centimeters", "centimetre", "centimetres");
            U("Length", "m", 1, "ft", "meter", "meters", "metre", "metres");
            U("Length", "km", 1000, "mi", "kilometer", "kilometers", "kilometre", "kilometres", "kms");
            U("Length", "in", 0.0254, "cm", "inch", "inches", "\"");
            U("Length", "ft", 0.3048, "m", "foot", "feet", "'");
            U("Length", "yd", 0.9144, "m", "yard", "yards");
            U("Length", "mi", 1609.344, "km", "mile", "miles");
            U("Length", "nmi", 1852, "km", "nautical mile", "nautical miles");
            // mass (kilograms)
            U("Weight", "mg", 1e-6, "g", "milligram", "milligrams");
            U("Weight", "g", 0.001, "oz", "gram", "grams", "gr");
            U("Weight", "kg", 1, "lb", "kilogram", "kilograms", "kilo", "kilos", "kgs");
            U("Weight", "t", 1000, "lb", "ton", "tons", "tonne", "tonnes");
            U("Weight", "oz", 0.028349523125, "g", "ounce", "ounces");
            U("Weight", "lb", 0.45359237, "kg", "pound", "pounds", "lbs");
            U("Weight", "st", 6.35029318, "kg", "stone", "stones");
            // volume (liters)
            U("Volume", "ml", 0.001, "fl oz", "milliliter", "milliliters", "millilitre", "millilitres");
            U("Volume", "cl", 0.01, "fl oz", "centiliter", "centiliters");
            U("Volume", "dl", 0.1, "cup", "deciliter", "deciliters");
            U("Volume", "l", 1, "gal", "liter", "liters", "litre", "litres", "ltr");
            U("Volume", "m³", 1000, "gal", "m3", "cubic meter", "cubic meters");
            U("Volume", "tsp", 0.00492892159375, "ml", "teaspoon", "teaspoons");
            U("Volume", "tbsp", 0.01478676478125, "ml", "tablespoon", "tablespoons");
            U("Volume", "fl oz", 0.0295735295625, "ml", "floz", "fluid ounce", "fluid ounces");
            U("Volume", "cup", 0.2365882365, "ml", "cups");
            U("Volume", "pt", 0.473176473, "l", "pint", "pints");
            U("Volume", "qt", 0.946352946, "l", "quart", "quarts");
            U("Volume", "gal", 3.785411784, "l", "gallon", "gallons");
            // speed (meters per second)
            U("Speed", "m/s", 1, "km/h", "mps", "meters per second");
            U("Speed", "km/h", 1 / 3.6, "mph", "kmh", "kph", "kmph", "kilometers per hour");
            U("Speed", "mph", 0.44704, "km/h", "miles per hour");
            U("Speed", "kn", 0.514444444, "km/h", "knot", "knots", "kt");
            U("Speed", "ft/s", 0.3048, "m/s", "fps");
            // area (square meters)
            U("Area", "cm²", 1e-4, "in²", "cm2", "sq cm");
            U("Area", "m²", 1, "ft²", "m2", "sqm", "sq m", "square meter", "square meters");
            U("Area", "km²", 1e6, "mi²", "km2", "sq km", "square kilometer", "square kilometers");
            U("Area", "ha", 1e4, "acre", "hectare", "hectares");
            U("Area", "in²", 0.00064516, "cm²", "in2", "sq in", "square inch", "square inches");
            U("Area", "ft²", 0.09290304, "m²", "ft2", "sqft", "sq ft", "square foot", "square feet");
            U("Area", "acre", 4046.8564224, "ha", "acres", "ac");
            U("Area", "mi²", 2589988.110336, "km²", "mi2", "sq mi", "square mile", "square miles");
            // data (bytes)
            U("Data", "bit", 0.125, "B", "bits");
            U("Data", "B", 1, "KB", "byte", "bytes");
            U("Data", "KB", 1e3, "MB", "kilobyte", "kilobytes", "kb");
            U("Data", "MB", 1e6, "GB", "megabyte", "megabytes", "mb");
            U("Data", "GB", 1e9, "MB", "gigabyte", "gigabytes", "gb");
            U("Data", "TB", 1e12, "GB", "terabyte", "terabytes", "tb");
            U("Data", "KiB", 1024, "KB", "kibibyte", "kib");
            U("Data", "MiB", 1048576, "MB", "mebibyte", "mib");
            U("Data", "GiB", 1073741824, "GB", "gibibyte", "gib");
            U("Data", "TiB", 1099511627776, "TB", "tebibyte", "tib");
            // time (seconds)
            U("Time", "ms", 0.001, "s", "millisecond", "milliseconds");
            U("Time", "s", 1, "min", "sec", "secs", "second", "seconds");
            U("Time", "min", 60, "h", "mins", "minute", "minutes");
            U("Time", "h", 3600, "min", "hr", "hrs", "hour", "hours");
            U("Time", "days", 86400, "h", "d", "day");
            U("Time", "weeks", 604800, "days", "w", "wk", "week");
            U("Time", "months", 2629800, "days", "month", "mo");
            U("Time", "years", 31557600, "days", "y", "yr", "yrs", "year");
            // energy (joules)
            U("Energy", "J", 1, "cal", "joule", "joules", "j");
            U("Energy", "kJ", 1000, "kcal", "kilojoule", "kilojoules", "kj");
            U("Energy", "cal", 4.184, "J", "calorie", "calories");
            U("Energy", "kcal", 4184, "kJ", "kilocalorie", "kilocalories", "Cal");
            U("Energy", "Wh", 3600, "kJ", "wh", "watt hour", "watt hours");
            U("Energy", "kWh", 3.6e6, "MJ", "kwh", "kilowatt hour", "kilowatt hours");
            U("Energy", "MJ", 1e6, "kWh", "mj", "megajoule", "megajoules");
            // temperature (special: offsets)
            U("Temperature", "°C", 0, "°F", "c", "celsius", "centigrade", "degc", "deg c", "°c");
            U("Temperature", "°F", 0, "°C", "f", "fahrenheit", "degf", "deg f", "°f");
            U("Temperature", "K", 0, "°C", "k", "kelvin", "kelvins");
        }

        static Unit Find(string s)
        {
            s = s.Trim().TrimEnd('.');
            if (s.Length == 0) return null;
            foreach (var u in Units) if (u.Name == s) return u;                 // exact first (keeps "B" vs "b")
            foreach (var u in Units) foreach (var a in u.Alias) if (a == s) return u;
            string sl = s.ToLowerInvariant();
            foreach (var u in Units) if (u.Name.ToLowerInvariant() == sl) return u;
            foreach (var u in Units) foreach (var a in u.Alias) if (a.ToLowerInvariant() == sl) return u;
            return null;
        }

        static double ToBase(Unit u, double v)
        {
            if (u.Kind != "Temperature") return v * u.F;
            if (u.Name == "°C") return v;
            if (u.Name == "°F") return (v - 32) * 5 / 9;
            return v - 273.15;
        }
        static double FromBase(Unit u, double v)
        {
            if (u.Kind != "Temperature") return v / u.F;
            if (u.Name == "°C") return v;
            if (u.Name == "°F") return v * 9 / 5 + 32;
            return v + 273.15;
        }

        static readonly Regex ConvTo = new Regex(@"^(-?(?:\d[\d.,]*|\.\d+))\s*(.+?)\s+(?:to|in|into|as|=|->|→|в|en|nach|in)\s+(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex ConvOne = new Regex(@"^(-?(?:\d[\d.,]*|\.\d+))\s*([^\d\s].*)$");
        static void Convert(string q, List<Answer> l)
        {
            Match m = ConvTo.Match(q);
            double v;
            if (m.Success && Num(m.Groups[1].Value, out v))
            {
                Unit a = Find(m.Groups[2].Value), b = Find(m.Groups[3].Value);
                if (a != null && b != null && a.Kind == b.Kind) { l.Add(Conv(v, a, b)); return; }
            }
            m = ConvOne.Match(q);
            if (m.Success && Num(m.Groups[1].Value, out v))
            {
                Unit a = Find(m.Groups[2].Value);
                if (a == null) return;
                var seen = new HashSet<string>();
                Unit p = Find(a.Partner);
                if (p != null && p != a) { l.Add(Conv(v, a, p)); seen.Add(p.Name); }
                // two more useful ones from the same kind
                foreach (var u in Units)
                {
                    if (l.Count >= 3) break;
                    if (u.Kind != a.Kind || u == a || seen.Contains(u.Name)) continue;
                    double r = FromBase(u, ToBase(a, v));
                    if (a.Kind != "Temperature" && (Math.Abs(r) < 0.01 || Math.Abs(r) > 1e4)) continue;   // only handy numbers
                    l.Add(Conv(v, a, u)); seen.Add(u.Name);
                }
            }
        }
        static Answer Conv(double v, Unit a, Unit b)
        {
            double r = FromBase(b, ToBase(a, v));
            string rs = Fmt(r);
            return new Answer { Title = Fmt(v) + " " + a.Name + " = " + rs + " " + b.Name, Sub = Lang.L(a.Kind) + " · " + Lang.L("Enter to copy"), Glyph = "⇄", Copy = rs.Replace(",", "") };
        }

        // ================================================================ world clock
        // City, Windows time zone, the same zone's IANA name (for Linux / Mono)
        static readonly string[][] Cities =
        {
            new[] { "London", "GMT Standard Time", "Europe/London" }, new[] { "Dublin", "GMT Standard Time", "Europe/Dublin" }, new[] { "Lisbon", "GMT Standard Time", "Europe/Lisbon" },
            new[] { "Reykjavik", "Greenwich Standard Time", "Atlantic/Reykjavik" }, new[] { "UTC", "UTC", "Etc/UTC" }, new[] { "GMT", "UTC", "Etc/UTC" },
            new[] { "Paris", "Romance Standard Time", "Europe/Paris" }, new[] { "Madrid", "Romance Standard Time", "Europe/Madrid" }, new[] { "Brussels", "Romance Standard Time", "Europe/Brussels" },
            new[] { "Berlin", "W. Europe Standard Time", "Europe/Berlin" }, new[] { "Amsterdam", "W. Europe Standard Time", "Europe/Amsterdam" }, new[] { "Rome", "W. Europe Standard Time", "Europe/Rome" },
            new[] { "Vienna", "W. Europe Standard Time", "Europe/Vienna" }, new[] { "Zurich", "W. Europe Standard Time", "Europe/Zurich" }, new[] { "Stockholm", "W. Europe Standard Time", "Europe/Stockholm" },
            new[] { "Oslo", "W. Europe Standard Time", "Europe/Oslo" }, new[] { "Copenhagen", "Romance Standard Time", "Europe/Copenhagen" },
            new[] { "Warsaw", "Central European Standard Time", "Europe/Warsaw" }, new[] { "Prague", "Central Europe Standard Time", "Europe/Prague" }, new[] { "Budapest", "Central Europe Standard Time", "Europe/Budapest" },
            new[] { "Athens", "GTB Standard Time", "Europe/Athens" }, new[] { "Bucharest", "GTB Standard Time", "Europe/Bucharest" }, new[] { "Helsinki", "FLE Standard Time", "Europe/Helsinki" },
            new[] { "Kyiv", "FLE Standard Time", "Europe/Kiev" }, new[] { "Kiev", "FLE Standard Time", "Europe/Kiev" }, new[] { "Istanbul", "Turkey Standard Time", "Europe/Istanbul" },
            new[] { "Moscow", "Russian Standard Time", "Europe/Moscow" }, new[] { "Tel Aviv", "Israel Standard Time", "Asia/Jerusalem" }, new[] { "Jerusalem", "Israel Standard Time", "Asia/Jerusalem" },
            new[] { "Cairo", "Egypt Standard Time", "Africa/Cairo" }, new[] { "Johannesburg", "South Africa Standard Time", "Africa/Johannesburg" }, new[] { "Lagos", "W. Central Africa Standard Time", "Africa/Lagos" },
            new[] { "Nairobi", "E. Africa Standard Time", "Africa/Nairobi" }, new[] { "Riyadh", "Arab Standard Time", "Asia/Riyadh" }, new[] { "Dubai", "Arabian Standard Time", "Asia/Dubai" },
            new[] { "Tehran", "Iran Standard Time", "Asia/Tehran" }, new[] { "Karachi", "Pakistan Standard Time", "Asia/Karachi" }, new[] { "Mumbai", "India Standard Time", "Asia/Kolkata" },
            new[] { "Delhi", "India Standard Time", "Asia/Kolkata" }, new[] { "New Delhi", "India Standard Time", "Asia/Kolkata" }, new[] { "Bangalore", "India Standard Time", "Asia/Kolkata" },
            new[] { "Bangkok", "SE Asia Standard Time", "Asia/Bangkok" }, new[] { "Jakarta", "SE Asia Standard Time", "Asia/Jakarta" }, new[] { "Hanoi", "SE Asia Standard Time", "Asia/Bangkok" },
            new[] { "Singapore", "Singapore Standard Time", "Asia/Singapore" }, new[] { "Kuala Lumpur", "Singapore Standard Time", "Asia/Kuala_Lumpur" }, new[] { "Manila", "Singapore Standard Time", "Asia/Manila" },
            new[] { "Hong Kong", "China Standard Time", "Asia/Hong_Kong" }, new[] { "Beijing", "China Standard Time", "Asia/Shanghai" }, new[] { "Shanghai", "China Standard Time", "Asia/Shanghai" },
            new[] { "Taipei", "Taipei Standard Time", "Asia/Taipei" }, new[] { "Seoul", "Korea Standard Time", "Asia/Seoul" }, new[] { "Tokyo", "Tokyo Standard Time", "Asia/Tokyo" },
            new[] { "Perth", "W. Australia Standard Time", "Australia/Perth" }, new[] { "Brisbane", "E. Australia Standard Time", "Australia/Brisbane" }, new[] { "Sydney", "AUS Eastern Standard Time", "Australia/Sydney" },
            new[] { "Melbourne", "AUS Eastern Standard Time", "Australia/Melbourne" }, new[] { "Auckland", "New Zealand Standard Time", "Pacific/Auckland" },
            new[] { "Honolulu", "Hawaiian Standard Time", "Pacific/Honolulu" }, new[] { "Anchorage", "Alaskan Standard Time", "America/Anchorage" },
            new[] { "Los Angeles", "Pacific Standard Time", "America/Los_Angeles" }, new[] { "San Francisco", "Pacific Standard Time", "America/Los_Angeles" }, new[] { "Seattle", "Pacific Standard Time", "America/Los_Angeles" },
            new[] { "Vancouver", "Pacific Standard Time", "America/Vancouver" }, new[] { "Denver", "Mountain Standard Time", "America/Denver" }, new[] { "Phoenix", "US Mountain Standard Time", "America/Phoenix" },
            new[] { "Chicago", "Central Standard Time", "America/Chicago" }, new[] { "Dallas", "Central Standard Time", "America/Chicago" }, new[] { "Houston", "Central Standard Time", "America/Chicago" },
            new[] { "Mexico City", "Central Standard Time (Mexico)", "America/Mexico_City" }, new[] { "New York", "Eastern Standard Time", "America/New_York" }, new[] { "NYC", "Eastern Standard Time", "America/New_York" },
            new[] { "Boston", "Eastern Standard Time", "America/New_York" }, new[] { "Washington", "Eastern Standard Time", "America/New_York" }, new[] { "Miami", "Eastern Standard Time", "America/New_York" },
            new[] { "Toronto", "Eastern Standard Time", "America/Toronto" }, new[] { "Montreal", "Eastern Standard Time", "America/Toronto" }, new[] { "Bogota", "SA Pacific Standard Time", "America/Bogota" },
            new[] { "Lima", "SA Pacific Standard Time", "America/Lima" }, new[] { "Santiago", "Pacific SA Standard Time", "America/Santiago" }, new[] { "Buenos Aires", "Argentina Standard Time", "America/Argentina/Buenos_Aires" },
            new[] { "Sao Paulo", "E. South America Standard Time", "America/Sao_Paulo" }, new[] { "São Paulo", "E. South America Standard Time", "America/Sao_Paulo" }, new[] { "Rio", "E. South America Standard Time", "America/Sao_Paulo" },
        };

        static readonly Regex TimeIn = new Regex(@"^(?:what(?:'s| is) the )?(?:time|clock)\s+(?:in|at)\s+(.+?)\??$|^(.+?)\s+time$|^time\s+(.+)$", RegexOptions.IgnoreCase);
        static void Clock(string q, DateTime now, List<Answer> l)
        {
            string ql = q.ToLowerInvariant();
            if (ql == "time" || ql == "what time is it" || ql == "clock" || ql == "now")
            {
                l.Add(new Answer { Title = now.ToString("t", CultureInfo.CurrentCulture), Sub = now.ToString("D", CultureInfo.CurrentCulture) + " · " + Lang.L("Local time"), Glyph = "◷", Copy = now.ToString("t", CultureInfo.CurrentCulture) });
                return;
            }
            var m = TimeIn.Match(q);
            string city = m.Success ? (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).Trim() : q;
            if (!m.Success && city.Length < 4) return;   // a bare city name: "tokyo"
            foreach (var c in Cities)
            {
                if (!c[0].Equals(city, StringComparison.OrdinalIgnoreCase)) continue;
                TimeZoneInfo z = Zone(c[1], c[2]);
                if (z == null) return;
                DateTime utc = now.Kind == DateTimeKind.Utc ? now : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(now, DateTimeKind.Unspecified), TimeZoneInfo.Local);
                DateTime there = TimeZoneInfo.ConvertTimeFromUtc(utc, z);
                double diff = Math.Round((there - now).TotalHours * 2) / 2;
                string rel = diff == 0 ? Lang.L("same time as here") : string.Format(Lang.L(diff > 0 ? "{0} h ahead" : "{0} h behind"), Fmt(Math.Abs(diff)));
                string day = there.Date == now.Date ? Lang.L("today") : there.Date > now.Date ? Lang.L("tomorrow") : Lang.L("yesterday");
                l.Add(new Answer { Title = c[0] + "  " + there.ToString("t", CultureInfo.CurrentCulture), Sub = there.ToString("dddd", CultureInfo.CurrentCulture) + ", " + day + " · " + rel, Glyph = "◷", Copy = there.ToString("t", CultureInfo.CurrentCulture) });
                return;
            }
        }
        static TimeZoneInfo Zone(string win, string iana)
        {
            if (win == "UTC") return TimeZoneInfo.Utc;
            try { return TimeZoneInfo.FindSystemTimeZoneById(win); } catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById(iana); } catch { }
            return null;
        }

        // ================================================================ dates
        static readonly Regex Until = new Regex(@"^(?:how (?:many )?(?:long|days) (?:until|till|to)|days? (?:until|till|to|left (?:until|till|to))|countdown to)\s+(.+?)\??$", RegexOptions.IgnoreCase);
        static readonly Regex Since = new Regex(@"^(?:days? since|how long since|how many days since)\s+(.+?)\??$", RegexOptions.IgnoreCase);
        static readonly Regex DayOf = new Regex(@"^(?:what day (?:is|was|will be)|day of)\s+(.+?)\??$", RegexOptions.IgnoreCase);
        static readonly Regex InDays = new Regex(@"^(in\s+)?(\d{1,5})\s+(days?|weeks?|months?)\s*(from (?:now|today)|ago)?$", RegexOptions.IgnoreCase);
        static void Dates(string q, DateTime now, List<Answer> l)
        {
            string ql = q.ToLowerInvariant();
            DateTime today = now.Date;
            if (ql == "today" || ql == "date" || ql == "what's the date" || ql == "what is the date" || ql == "week" || ql == "week number")
            {
                int week = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(today, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
                int days = DateTime.IsLeapYear(today.Year) ? 366 : 365;
                l.Add(new Answer { Title = today.ToString("D", CultureInfo.CurrentCulture), Sub = string.Format(Lang.L("Week {0} · day {1} of {2}"), week, today.DayOfYear, days), Glyph = "▦", Copy = today.ToString("d", CultureInfo.CurrentCulture) });
                return;
            }
            Match m; DateTime d;
            if ((m = Until.Match(q)).Success && When(m.Groups[1].Value, today, true, out d))
            {
                int n = (int)(d - today).TotalDays;
                string t = n == 0 ? Lang.L("It's today!") : n == 1 ? Lang.L("1 day") : string.Format(Lang.L("{0} days"), n.ToString("#,0", Inv));
                string extra = n >= 14 ? " · " + string.Format(Lang.L("{0} weeks and {1} days"), n / 7, n % 7) : "";
                l.Add(new Answer { Title = t, Sub = string.Format(Lang.L("Until {0}"), d.ToString("D", CultureInfo.CurrentCulture)) + extra, Glyph = "⏳", Copy = n.ToString(Inv) });
                return;
            }
            if ((m = Since.Match(q)).Success && When(m.Groups[1].Value, today, false, out d))
            {
                int n = (int)(today - d).TotalDays;
                l.Add(new Answer { Title = string.Format(Lang.L("{0} days"), n.ToString("#,0", Inv)), Sub = string.Format(Lang.L("Since {0}"), d.ToString("D", CultureInfo.CurrentCulture)) + (n >= 365 ? " · " + string.Format(Lang.L("about {0} years"), Fmt(Math.Round(n / 365.2425, 1))) : ""), Glyph = "⏳", Copy = n.ToString(Inv) });
                return;
            }
            if ((m = DayOf.Match(q)).Success && When(m.Groups[1].Value, today, true, out d))
            {
                l.Add(new Answer { Title = d.ToString("dddd", CultureInfo.CurrentCulture), Sub = d.ToString("D", CultureInfo.CurrentCulture), Glyph = "▦", Copy = d.ToString("dddd", CultureInfo.CurrentCulture) });
                return;
            }
            // "in 3 weeks", "10 days from now", "2 months ago" (a bare "3 days" stays a conversion)
            if ((m = InDays.Match(q)).Success && (m.Groups[1].Success || m.Groups[4].Success))
            {
                int n = int.Parse(m.Groups[2].Value, Inv); string u = m.Groups[3].Value.ToLowerInvariant(); bool ago = m.Groups[4].Value.ToLowerInvariant() == "ago";
                if (ago) n = -n;
                d = u.StartsWith("day") ? today.AddDays(n) : u.StartsWith("week") ? today.AddDays(7 * n) : today.AddMonths(n);
                l.Add(new Answer { Title = d.ToString("D", CultureInfo.CurrentCulture), Sub = q, Glyph = "▦", Copy = d.ToString("d", CultureInfo.CurrentCulture) });
            }
        }

        /// <summary>A date from words: "christmas", "new year", "25 dec", "dec 25", "2027-03-01", "friday"...</summary>
        static bool When(string s, DateTime today, bool future, out DateTime d)
        {
            s = s.Trim().TrimEnd('?', '.', '!').Trim();
            string sl = s.ToLowerInvariant();
            int y = today.Year;
            DateTime fixedDay = DateTime.MinValue;
            switch (sl)
            {
                case "christmas": case "xmas": case "christmas day": fixedDay = new DateTime(y, 12, 25); break;
                case "christmas eve": fixedDay = new DateTime(y, 12, 24); break;
                case "new year": case "new years": case "new year's": case "new year's day": case "new years day": fixedDay = new DateTime(y + (future ? 1 : 0), 1, 1); break;
                case "new year's eve": case "new years eve": fixedDay = new DateTime(y, 12, 31); break;
                case "halloween": fixedDay = new DateTime(y, 10, 31); break;
                case "valentine's day": case "valentines day": case "valentines": case "valentine": fixedDay = new DateTime(y, 2, 14); break;
                case "summer": fixedDay = new DateTime(y, 6, 21); break;
                case "winter": fixedDay = new DateTime(y, 12, 21); break;
                case "spring": fixedDay = new DateTime(y, 3, 20); break;
                case "autumn": case "fall": fixedDay = new DateTime(y, 9, 22); break;
                case "tomorrow": d = today.AddDays(1); return true;
                case "yesterday": d = today.AddDays(-1); return true;
                case "today": d = today; return true;
                case "weekend": case "the weekend": { int add = ((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7; d = today.AddDays(add); return true; }
            }
            if (fixedDay != DateTime.MinValue)
            {
                d = fixedDay;
                if (future && d < today) d = d.AddYears(1);
                if (!future && d > today) d = d.AddYears(-1);
                return true;
            }
            foreach (DayOfWeek wd in Enum.GetValues(typeof(DayOfWeek)))
                if (sl == wd.ToString().ToLowerInvariant() || sl == "next " + wd.ToString().ToLowerInvariant())
                {
                    int add = ((int)wd - (int)today.DayOfWeek + 7) % 7; if (add == 0) add = 7;
                    d = today.AddDays(future ? add : add - 7); return true;
                }
            string[] fmts = { "yyyy-MM-dd", "yyyy/MM/dd", "d MMM yyyy", "d MMMM yyyy", "MMM d yyyy", "MMMM d yyyy", "MMM d, yyyy", "MMMM d, yyyy", "d.M.yyyy", "d/M/yyyy" };
            if (DateTime.TryParseExact(s, fmts, Inv, DateTimeStyles.AllowWhiteSpaces, out d)) return true;
            string[] noYear = { "d MMM", "d MMMM", "MMM d", "MMMM d", "d.M", "d.M." };
            if (DateTime.TryParseExact(s, noYear, Inv, DateTimeStyles.AllowWhiteSpaces, out d))
            {
                d = new DateTime(y, d.Month, d.Day);
                if (future && d < today) d = d.AddYears(1);
                if (!future && d > today) d = d.AddYears(-1);
                return true;
            }
            if (s.Length >= 6 && DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out d)) { d = d.Date; return true; }
            d = DateTime.MinValue; return false;
        }

        // ================================================================ colors
        static readonly Regex Hex = new Regex(@"^#?([0-9a-f]{3}|[0-9a-f]{6})$", RegexOptions.IgnoreCase);
        static readonly Regex Rgb = new Regex(@"^rgba?\s*\(\s*(\d{1,3})\s*[, ]\s*(\d{1,3})\s*[, ]\s*(\d{1,3})\s*(?:[,/]\s*[\d.]+%?\s*)?\)$", RegexOptions.IgnoreCase);
        static readonly Regex Hsl = new Regex(@"^hsla?\s*\(\s*(\d{1,3}(?:\.\d+)?)\s*(?:deg)?\s*[, ]\s*(\d{1,3}(?:\.\d+)?)%\s*[, ]\s*(\d{1,3}(?:\.\d+)?)%\s*(?:[,/]\s*[\d.]+%?\s*)?\)$", RegexOptions.IgnoreCase);
        static void Colors(string q, List<Answer> l)
        {
            Color c = Color.Empty; Match m;
            if ((m = Hex.Match(q)).Success && (q.StartsWith("#") || (q.Length == 6 && Regex.IsMatch(q, @"\d") && Regex.IsMatch(q, "[a-f]", RegexOptions.IgnoreCase))))
            {
                string h = m.Groups[1].Value; if (h.Length == 3) h = "" + h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
                c = Color.FromArgb(255, System.Convert.ToInt32(h.Substring(0, 2), 16), System.Convert.ToInt32(h.Substring(2, 2), 16), System.Convert.ToInt32(h.Substring(4, 2), 16));
            }
            else if ((m = Rgb.Match(q)).Success)
            {
                int r = int.Parse(m.Groups[1].Value), g = int.Parse(m.Groups[2].Value), b = int.Parse(m.Groups[3].Value);
                if (r > 255 || g > 255 || b > 255) return;
                c = Color.FromArgb(255, r, g, b);
            }
            else if ((m = Hsl.Match(q)).Success)
                c = FromHsl(double.Parse(m.Groups[1].Value, Inv), double.Parse(m.Groups[2].Value, Inv) / 100, double.Parse(m.Groups[3].Value, Inv) / 100);
            if (c.IsEmpty) return;
            string hex = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            string rgb = string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
            double hh, ss, ll; ToHsl(c, out hh, out ss, out ll);
            string hsl = string.Format(Inv, "hsl({0:0}, {1:0}%, {2:0}%)", hh, ss * 100, ll * 100);
            l.Add(new Answer { Title = hex, Sub = Lang.L("Color · Enter to copy"), Swatch = c, Copy = hex });
            l.Add(new Answer { Title = rgb, Sub = Lang.L("Color · Enter to copy"), Swatch = c, Copy = rgb });
            l.Add(new Answer { Title = hsl, Sub = Lang.L("Color · Enter to copy"), Swatch = c, Copy = hsl });
        }
        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2; h = 0; s = 0;
            if (max == min) return;
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0); else if (max == g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
            h *= 60;
        }
        static Color FromHsl(double h, double s, double l)
        {
            h = ((h % 360) + 360) % 360 / 360; s = Math.Max(0, Math.Min(1, s)); l = Math.Max(0, Math.Min(1, l));
            Func<double, double, double, double> f = (p, q, t) => { if (t < 0) t += 1; if (t > 1) t -= 1; if (t < 1.0 / 6) return p + (q - p) * 6 * t; if (t < 0.5) return q; if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6; return p; };
            double r, g, b;
            if (s == 0) r = g = b = l;
            else { double q2 = l < 0.5 ? l * (1 + s) : l + s - l * s, p2 = 2 * l - q2; r = f(p2, q2, h + 1.0 / 3); g = f(p2, q2, h); b = f(p2, q2, h - 1.0 / 3); }
            return Color.FromArgb(255, (int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));
        }
    }
}
