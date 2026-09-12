namespace Clipwell.Core;

/// <summary>Russian needs three plural forms; English two.</summary>
public static class Plural
{
    public static string Characters(int count) =>
        L.IsRussian
            ? $"{count} {RuForm(count, "символ", "символа", "символов")}"
            : count == 1 ? "1 character" : $"{count} characters";

    public static string Results(int count) =>
        L.IsRussian
            ? $"{count} {RuForm(count, "результат", "результата", "результатов")}"
            : count == 1 ? "1 result" : $"{count} results";

    public static string Items(int count) =>
        L.IsRussian
            ? $"{count} {RuForm(count, "элемент", "элемента", "элементов")}"
            : count == 1 ? "1 item" : $"{count} items";

    public static string RuForm(int count, string one, string few, string many)
    {
        var n = Math.Abs(count) % 100;
        var n1 = n % 10;
        if (n > 10 && n < 20) return many;
        if (n1 == 1) return one;
        if (n1 >= 2 && n1 <= 4) return few;
        return many;
    }
}
