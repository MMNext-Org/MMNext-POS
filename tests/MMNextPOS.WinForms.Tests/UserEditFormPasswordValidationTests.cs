using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class UserEditFormPasswordValidationTests
    {
        [Fact]
        public void ExistingUser_BlankPasswordFieldsAllowProfileEditAndPreserveHash()
        {
            RunOnSta(() =>
            {
                var user = CreateExistingUser();
                var originalHash = user.PasswordHash;
                using var form = new UserEditForm(user);

                Assert.True(GetField<SimpleButton>(form, "_okButton").Enabled);
                form.SaveEntityData(user);

                Assert.Equal(originalHash, user.PasswordHash);
            });
        }

        [Fact]
        public void ExistingUser_MismatchedPasswordConfirmationDisablesSaveAndRejectsDirectSave()
        {
            RunOnSta(() =>
            {
                using var form = new UserEditForm(CreateExistingUser());
                SetPasswordFields(form, "change1", "different");

                Assert.False(GetField<SimpleButton>(form, "_okButton").Enabled);
                Assert.Throws<ArgumentException>(() => form.SaveEntityData(CreateExistingUser()));
            });
        }

        [Fact]
        public void ExistingUser_ShortMatchingPasswordDisablesSaveAndRejectsDirectSave()
        {
            RunOnSta(() =>
            {
                using var form = new UserEditForm(CreateExistingUser());
                SetPasswordFields(form, "short", "short");

                Assert.False(GetField<SimpleButton>(form, "_okButton").Enabled);
                Assert.Throws<ArgumentException>(() => form.SaveEntityData(CreateExistingUser()));
            });
        }

        [Fact]
        public void ExistingUser_ValidMatchingPasswordMustUseDedicatedFlow()
        {
            RunOnSta(() =>
            {
                var user = CreateExistingUser();
                var originalHash = user.PasswordHash;
                using var form = new UserEditForm(user);
                SetPasswordFields(form, "change1", "change1");

                Assert.True(GetField<TextEdit>(form, "_passwordEdit").ReadOnly);
                Assert.False(GetField<SimpleButton>(form, "_okButton").Enabled);
                Assert.Throws<ArgumentException>(() => form.SaveEntityData(user));

                Assert.Equal(originalHash, user.PasswordHash);
            });
        }

        [Fact]
        public void NewUser_ValidMatchingPasswordIsHashedForInsert()
        {
            RunOnSta(() =>
            {
                using var form = new UserEditForm();
                SetPasswordFields(form, "create1", "create1");
                var user = new User();

                form.SaveEntityData(user);

                Assert.True(BCrypt.Net.BCrypt.Verify("create1", user.PasswordHash));
            });
        }

        private static User CreateExistingUser()
        {
            return new User
            {
                Id = 17,
                Username = "cashier",
                Email = "cashier@example.test",
                FullName = "Cashier User",
                PasswordHash = "existing-hash"
            };
        }

        private static void SetPasswordFields(UserEditForm form, string password, string confirmation)
        {
            GetField<TextEdit>(form, "_passwordEdit").Text = password;
            GetField<TextEdit>(form, "_confirmPasswordEdit").Text = confirmation;
        }

        private static void RunOnSta(Action test)
        {
            Exception? failure = null;
            var thread = new Thread(() => failure = Record.Exception(test));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure is not null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private static T GetField<T>(object instance, string name)
            where T : class
        {
            for (var type = instance.GetType(); type is not null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field?.GetValue(instance) is T value)
                    return value;
            }

            throw new InvalidOperationException($"Field '{name}' was not found on {instance.GetType().Name}.");
        }
    }
}
