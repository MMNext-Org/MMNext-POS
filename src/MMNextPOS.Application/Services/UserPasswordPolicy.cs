using System;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Shared password requirements for user creation and password changes.
    /// </summary>
    public static class UserPasswordPolicy
    {
        public const int MinimumPasswordLength = 6;

        public static string MinimumLengthMessage =>
            $"New password must be at least {MinimumPasswordLength} characters long.";

        public static string ChangeValidationMessage =>
            $"Enter matching passwords that are at least {MinimumPasswordLength} characters long.";

        public static bool MeetsMinimumLength(string? password)
        {
            return !string.IsNullOrWhiteSpace(password) && password.Length >= MinimumPasswordLength;
        }

        /// <summary>
        /// Validates a password change. Existing-user edits may leave both fields blank;
        /// account creation requires a password. If either change field is populated,
        /// both must be populated, meet the minimum length, and match exactly.
        /// </summary>
        public static bool IsValidPasswordChange(string? password, string? confirmation, bool isRequired)
        {
            var hasPassword = !string.IsNullOrEmpty(password);
            var hasConfirmation = !string.IsNullOrEmpty(confirmation);

            if (!hasPassword && !hasConfirmation)
                return !isRequired;

            if (!hasPassword || !hasConfirmation)
                return false;

            return MeetsMinimumLength(password) &&
                string.Equals(password, confirmation, StringComparison.Ordinal);
        }
    }
}
