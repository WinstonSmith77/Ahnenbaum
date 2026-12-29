using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>An entry of the pedigree with its Ahnentafel number (subject 1, father 2n, mother 2n+1).</summary>
public record Ancestor(long Number, int Generation, Person Person);

public static class Pedigree
{
    /// <summary>
    /// Collects all known ancestors of a person, sorted by Ahnentafel number.
    /// If a person appears more than once (pedigree collapse), they are listed under every number.
    /// </summary>
    public static IReadOnlyList<Ancestor> Build(IReadOnlyDictionary<int, Person> people, int subjectId, int maxGenerations = 62)
    {
        var result = new List<Ancestor>();
        if (!people.TryGetValue(subjectId, out var subject))
        {
            return result;
        }

        var path = new HashSet<int>();
        Visit(subject, 1, 0);
        result.Sort((a, b) => a.Number.CompareTo(b.Number));
        return result;

        void Visit(Person person, long number, int generation)
        {
            // Guard against broken data in which someone would be their own ancestor.
            if (!path.Add(person.Id))
            {
                return;
            }

            result.Add(new Ancestor(number, generation, person));
            if (generation < maxGenerations)
            {
                if (person.FatherId is int fatherId && people.TryGetValue(fatherId, out var father))
                {
                    Visit(father, number * 2, generation + 1);
                }

                if (person.MotherId is int motherId && people.TryGetValue(motherId, out var mother))
                {
                    Visit(mother, number * 2 + 1, generation + 1);
                }
            }

            path.Remove(person.Id);
        }
    }

    /// <summary>Returns the ids of all descendants of a person (not including the person).</summary>
    public static HashSet<int> Descendants(IEnumerable<Person> people, int personId)
    {
        var childrenOf = people
            .SelectMany(p => p.ParentIds, (p, parent) => (Parent: parent, Child: p.Id))
            .ToLookup(x => x.Parent, x => x.Child);

        var found = new HashSet<int>();
        var open = new Stack<int>();
        open.Push(personId);
        while (open.Count > 0)
        {
            foreach (var child in childrenOf[open.Pop()])
            {
                if (child != personId && found.Add(child))
                {
                    open.Push(child);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Describes the relationship of an ancestor number (2 to 31) to the subject, e.g. "Great-grandmother". The grandparents are the
    /// father's and the mother's parents, as Danish has words of its own for them.
    /// </summary>
    public static string Relationship(long number)
    {
        var generation = (int)(63 - long.LeadingZeroCount(number));
        var male = number % 2 == 0;
        var parent = male ? "father" : "mother";
        return generation switch
        {
            1 => male ? "Father" : "Mother",
            2 => number < 6 ? $"Father's {parent}" : $"Mother's {parent}",
            3 => $"Great-grand{parent}",
            4 => $"Great-great-grand{parent}",
            _ => throw new ArgumentOutOfRangeException(nameof(number), number, "Only the first four generations have names."),
        };
    }
}
