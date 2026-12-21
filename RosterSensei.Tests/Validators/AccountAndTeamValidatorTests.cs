using FluentValidation;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Validators;

namespace RosterSensei.Tests.Validators;

// The request rules for the account and roster endpoints. The API runs these before any controller.
public class AccountAndTeamValidatorTests
{
    [Theory]
    [InlineData("Sensei Five")]
    [InlineData("abc")]
    [InlineData("Team 2026")]
    public void A_team_name_with_letters_numbers_and_spaces_is_valid(string name) =>
        AssertValid(new CreateTeamDtoValidator(), new CreateTeamDto { Name = name });

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("Team-One")]
    [InlineData("Ninjas_in_Pyjamas")]
    [InlineData("<script>")]
    public void A_bad_team_name_is_rejected(string name) =>
        AssertInvalid(new CreateTeamDtoValidator(), new CreateTeamDto { Name = name }, nameof(CreateTeamDto.Name));

    [Fact]
    public void A_team_name_can_be_50_characters_but_not_51()
    {
        AssertValid(new CreateTeamDtoValidator(), new CreateTeamDto { Name = new string('a', 50) });
        AssertInvalid(new CreateTeamDtoValidator(), new CreateTeamDto { Name = new string('a', 51) }, nameof(CreateTeamDto.Name));
    }

    [Theory]
    [InlineData("alice")]
    [InlineData("s1mple")]
    [InlineData("Ninjas in Pyjamas")]
    [InlineData("  padded  ")]
    [InlineData("Ünïcödé ✓")]
    [InlineData("🦊🦊🦊")]
    [InlineData("Nguye\u0302\u0303n")] // Vietnamese typed as separate marks
    [InlineData("กิ่งไม้")] // Thai: a vowel and a tone mark on one letter
    [InlineData("क्षत्रिय")]
    public void A_display_name_with_any_visible_characters_is_valid(string name) =>
        AssertValid(new ChangeDisplayNameDtoValidator(), new ChangeDisplayNameDto { DisplayName = name });

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("a\u0000bc")]
    [InlineData("ali\u200Bce")]
    [InlineData("Za\u0300\u0301\u0302\u0303lgo")]
    public void A_bad_display_name_is_rejected(string name) =>
        AssertInvalid(new ChangeDisplayNameDtoValidator(), new ChangeDisplayNameDto { DisplayName = name }, nameof(ChangeDisplayNameDto.DisplayName));

    [Fact]
    public void A_display_name_can_be_32_characters_but_not_33()
    {
        AssertValid(new ChangeDisplayNameDtoValidator(), new ChangeDisplayNameDto { DisplayName = new string('a', 32) });
        AssertInvalid(new ChangeDisplayNameDtoValidator(), new ChangeDisplayNameDto { DisplayName = new string('a', 33) }, nameof(ChangeDisplayNameDto.DisplayName));
    }

    [Theory]
    [InlineData("Captain")]
    [InlineData("officer")]
    [InlineData("PLAYER")]
    public void Every_team_role_is_accepted_in_any_case(string role) =>
        AssertValid(new ChangeRoleDtoValidator(), new ChangeRoleDto { NewRole = role });

    // "Owner" is not a TeamRole, so it fails here before the service's own check. Numbers are refused so a
    // client can't send an enum value that isn't defined.
    [Theory]
    [InlineData("")]
    [InlineData("Owner")]
    [InlineData("Manager")]
    [InlineData("3")]
    [InlineData("99")]
    public void An_unknown_role_is_rejected(string role) =>
        AssertInvalid(new ChangeRoleDtoValidator(), new ChangeRoleDto { NewRole = role }, nameof(ChangeRoleDto.NewRole));

    [Fact]
    public void Transferring_ownership_needs_a_new_owner()
    {
        AssertInvalid(new TransferOwnershipDtoValidator(), new TransferOwnershipDto { NewOwnerId = "" }, nameof(TransferOwnershipDto.NewOwnerId));
        AssertValid(new TransferOwnershipDtoValidator(), new TransferOwnershipDto { NewOwnerId = "bob" });
    }

    private static void AssertValid<T>(IValidator<T> validator, T dto)
    {
        var result = validator.Validate(dto);
        Assert.True(result.IsValid, string.Join(" ", result.Errors.Select(e => e.ErrorMessage)));
    }

    private static void AssertInvalid<T>(IValidator<T> validator, T dto, string property)
    {
        var result = validator.Validate(dto);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }
}
