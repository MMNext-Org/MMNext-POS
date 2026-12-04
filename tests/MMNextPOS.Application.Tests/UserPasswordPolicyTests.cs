using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class UserPasswordPolicyTests
    {
        [Theory]
        [InlineData(null, null, false, true)]
        [InlineData("", "", false, true)]
        [InlineData(null, null, true, false)]
        [InlineData("change1", null, false, false)]
        [InlineData(null, "change1", false, false)]
        [InlineData("change1", "different", false, false)]
        [InlineData("short", "short", false, false)]
        [InlineData("      ", "      ", false, false)]
        [InlineData("change1", "change1", true, true)]
        [InlineData("change1", "change1", false, true)]
        public void IsValidPasswordChange_EnforcesOptionalityLengthAndConfirmation(
            string? password,
            string? confirmation,
            bool isRequired,
            bool expected)
        {
            var result = UserPasswordPolicy.IsValidPasswordChange(password, confirmation, isRequired);

            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("     ", false)]
        [InlineData("12345", false)]
        [InlineData("123456", true)]
        public void MeetsMinimumLength_UsesSixCharacterBoundary(string? password, bool expected)
        {
            var result = UserPasswordPolicy.MeetsMinimumLength(password);

            Assert.Equal(expected, result);
        }
    }
}
