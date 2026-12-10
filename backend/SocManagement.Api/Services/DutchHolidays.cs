namespace SocManagement.Api.Services;

// Nationale feestdagen in Nederland. Op deze dagen loopt de kantoortijden-klok niet.
// We volgen de Algemene termijnenwet: nieuwjaarsdag, Pasen, Koningsdag, Bevrijdingsdag (5 mei),
// Hemelvaartsdag, Pinksteren en Kerstmis. Goede Vrijdag staat daar niet in.
public static class DutchHolidays
{
    public static bool IsHoliday(DateOnly day)
    {
        // Vaste datums.
        if ((day.Month, day.Day) is (1, 1) or (5, 5) or (12, 25) or (12, 26))
        {
            return true;
        }

        if (day == KingsDay(day.Year))
        {
            return true;
        }

        // Feestdagen die van Pasen afhangen.
        var easter = EasterSunday(day.Year);
        return day == easter                 // Eerste Paasdag
            || day == easter.AddDays(1)      // Tweede Paasdag
            || day == easter.AddDays(39)     // Hemelvaartsdag
            || day == easter.AddDays(49)     // Eerste Pinksterdag
            || day == easter.AddDays(50);    // Tweede Pinksterdag
    }

    // Koningsdag is 27 april, of 26 april als 27 april op een zondag valt.
    private static DateOnly KingsDay(int year)
    {
        var day = new DateOnly(year, 4, 27);
        return day.DayOfWeek == DayOfWeek.Sunday ? day.AddDays(-1) : day;
    }

    // Paaszondag volgens de bekende rekenregel (Meeus/Jones/Butcher) voor de gregoriaanse kalender.
    private static DateOnly EasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var dayOfMonth = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, dayOfMonth);
    }
}
