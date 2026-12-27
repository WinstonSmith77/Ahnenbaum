using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Components;

/// <summary>A person typed into the inline form, not saved yet. <see cref="NewLastName"/> is set for a last name not in the list.</summary>
public record NewPersonDraft(
    List<string> FirstNames, string? MainFirstName, int? LastNameId, string? NewLastName, Sex Sex, string? BirthDate,
    List<Certainty> FirstNameCertainties, FieldCertainties Certainty);
