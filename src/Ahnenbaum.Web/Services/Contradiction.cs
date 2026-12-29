using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// Details that cannot all be right, or hardly so, e.g. a child born before its mother. They are only pointed out, not refused:
/// old records do contradict each other. <paramref name="Text"/> is a resource key, <paramref name="Args"/> fills its placeholders.
/// </summary>
public sealed record Contradiction(string Who, string Text, IReadOnlyList<object> Args, string EditUrl)
{
    private const int LongestLife = 120;
    private const int YoungestParent = 12;
    private const int OldestMother = 55;
    private const int OldestFather = 80;

    /// <summary>A child can be born this many days after the death of its father.</summary>
    private const int LongestPregnancy = 300;

    /// <summary>"About 1850" and "estimated 1850" may be this many years off.</summary>
    private const int VagueYears = 5;

    /// <summary>All texts, for the check of the translations.</summary>
    public static readonly IReadOnlyList<string> TextKeys =
    [
        "died before being born", "born in the future", "died in the future", "lived longer than {0} years",
        "born before the father, {0}", "born before the mother, {0}",
        "the father, {0}, was younger than {1} at the birth", "the mother, {0}, was younger than {1} at the birth",
        "the father, {0}, was older than {1} at the birth", "the mother, {0}, was older than {1} at the birth",
        "born long after the death of the father, {0}", "born after the death of the mother, {0}",
        "the father, {0}, is recorded as female", "the mother, {0}, is recorded as male",
        "married before the birth of {0}", "married after the death of {0}", "divorced before the wedding",
    ];

    /// <summary>
    /// The contradictions among the people (with their names) and marriages. Vague dates count only as far as they are certain:
    /// "1850" and "Mar 1850" fit together, whatever the order.
    /// </summary>
    public static List<Contradiction> Find(IReadOnlyCollection<Person> people, IEnumerable<Marriage> marriages, DateOnly today)
    {
        var result = new List<Contradiction>();
        var byId = people.ToDictionary(p => p.Id);
        foreach (var person in people)
        {
            AddLife(result, person, today);
            if (person.FatherId is int f && byId.TryGetValue(f, out var father))
            {
                AddParent(result, person, father, isFather: true);
            }

            if (person.MotherId is int m && byId.TryGetValue(m, out var mother))
            {
                AddParent(result, person, mother, isFather: false);
            }
        }

        foreach (var marriage in marriages)
        {
            if (byId.TryGetValue(marriage.Person1Id, out var spouse1) && byId.TryGetValue(marriage.Person2Id, out var spouse2))
            {
                AddMarriage(result, marriage, spouse1, spouse2);
            }
        }

        return result;
    }

    private static void AddLife(List<Contradiction> result, Person person, DateOnly today)
    {
        var birth = Span(person.BirthDate);
        var death = Span(person.DeathDate);
        if (birth.Earliest > today)
        {
            Add("born in the future");
        }

        if (death.Earliest > today)
        {
            Add("died in the future");
        }

        if (death.Latest < birth.Earliest)
        {
            Add("died before being born");
        }
        else if (death.Earliest >= Plus(birth.Latest, LongestLife + 1))
        {
            Add("lived longer than {0} years", LongestLife);
        }

        void Add(string text, params object[] args) => result.Add(OfPerson(person, text, args));
    }

    private static void AddParent(List<Contradiction> result, Person child, Person parent, bool isFather)
    {
        var birth = Span(child.BirthDate);
        var parentBirth = Span(parent.BirthDate);
        var parentDeath = Span(parent.DeathDate);
        var oldest = isFather ? OldestFather : OldestMother;

        if (parent.Sex == (isFather ? Sex.Female : Sex.Male))
        {
            Add(isFather ? "the father, {0}, is recorded as female" : "the mother, {0}, is recorded as male");
        }

        if (birth.Latest < parentBirth.Earliest)
        {
            Add(isFather ? "born before the father, {0}" : "born before the mother, {0}");
        }
        else if (birth.Latest < Plus(parentBirth.Earliest, YoungestParent))
        {
            Add(isFather ? "the father, {0}, was younger than {1} at the birth" : "the mother, {0}, was younger than {1} at the birth", YoungestParent);
        }
        else if (birth.Earliest >= Plus(parentBirth.Latest, oldest + 1))
        {
            Add(isFather ? "the father, {0}, was older than {1} at the birth" : "the mother, {0}, was older than {1} at the birth", oldest);
        }

        if (isFather ? birth.Earliest?.DayNumber - parentDeath.Latest?.DayNumber > LongestPregnancy : parentDeath.Latest < birth.Earliest)
        {
            Add(isFather ? "born long after the death of the father, {0}" : "born after the death of the mother, {0}");
        }

        void Add(string text, params object[] more) => result.Add(OfPerson(child, text, [parent.FullName, .. more]));
    }

    private static void AddMarriage(List<Contradiction> result, Marriage marriage, Person spouse1, Person spouse2)
    {
        var wedding = Span(marriage.Date);
        foreach (var spouse in new[] { spouse1, spouse2 })
        {
            if (wedding.Latest < Span(spouse.BirthDate).Earliest)
            {
                Add("married before the birth of {0}", spouse.FullName);
            }

            if (Span(spouse.DeathDate).Latest < wedding.Earliest)
            {
                Add("married after the death of {0}", spouse.FullName);
            }
        }

        if (marriage.Divorced && Span(marriage.DivorceDate).Latest < wedding.Earliest)
        {
            Add("divorced before the wedding");
        }

        void Add(string text, params object[] args) => result.Add(new(
            $"{spouse1.FullName} & {spouse2.FullName}", text, args, $"marriage/{marriage.Id}/edit?personId={spouse1.Id}"));
    }

    private static Contradiction OfPerson(Person person, string text, object[] args) =>
        new(person.FullName, text, args, $"person/{person.Id}/edit");

    /// <summary>The first and last day the date can mean, with some leeway for "about" and "estimated".</summary>
    private static (DateOnly? Earliest, DateOnly? Latest) Span(string? date)
    {
        var (earliest, latest) = GenealogyDate.Range(date);
        return GenealogyDate.IsVague(date) ? (Plus(earliest, -VagueYears), Plus(latest, VagueYears)) : (earliest, latest);
    }

    /// <summary>The day so many years later, at most the last day there is (or the first one).</summary>
    private static DateOnly? Plus(DateOnly? day, int years) => day is not { } known ? null
        : known.Year + years > DateOnly.MaxValue.Year ? DateOnly.MaxValue
        : known.Year + years < DateOnly.MinValue.Year ? DateOnly.MinValue
        : known.AddYears(years);
}
