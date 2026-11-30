using System;
using System.Collections.Generic;
using System.Text;
using System.ComponentModel.DataAnnotations;
using FoodManagementProject.Models;
using Microsoft.AspNetCore.Http;


namespace FoodManagementProject.Tests
{
    public class PasswordRulesTests
    {
        private static bool isValid(string password)
        {
            var model = new RegisterViewModel { DisplayName = "Test", Email = "test@example.com", Password = password };
            var context = new ValidationContext(model) { MemberName = nameof(RegisterViewModel.Password) };

            return Validator.TryValidateProperty(password, context, new List<ValidationResult>());

        }

        [Fact]
        public void Password_Empty_IsRejected()
        {
            Assert.False(isValid(""));
        }

        [Fact]
        public void Password_SevenCharacters_IsRejected()
        {
            Assert.False(isValid("Pas1@as"));
        }

        [Fact]
        public void Password_ExactlyEightCharacters_IsAccepted()
        {
            Assert.True(isValid("pasS1@as"));
        }

        [Fact]
        public void Password_NoLetter_IsRejected()
        {
            Assert.False(isValid("12345678@"));
        }

        [Fact]
        public void Password_NoNumber_IsRejected()
        {
            Assert.False(isValid("Password!"));
        }

        [Fact]
        public void Password_NoSpecialCharacter_IsRejected()
        {
            Assert.False(isValid("Password1"));
        }

        [Fact]
        public void Password_OverMaximumLength_IsRejected()
        {
            Assert.False(isValid("Aa8$" + new string('c', 97)));
        }

        [Fact]
        public void Password_AllRulesMet_IsAccepted()
        {
            Assert.True(isValid("2026@FreshY"));
        }

        [Fact]
        public void ResetPassword_ConfirmationDiffers_IsRejected()
        {
            var model = new ResetPasswordViewModel { Token = "abc", Password = "2026@FreshY", ConfirmPassword = "2026$FreshY" };

            var isValid = Validator.TryValidateObject(model, new ValidationContext(model), new List<ValidationResult>(), validateAllProperties: true);

            Assert.False(isValid);
        }

        [Fact]
        public void ResetPassword_ConfirmationMatches_IsAccepted()
        {
            var model = new ResetPasswordViewModel { Token = "abc", Password = "2026@FreshY", ConfirmPassword = "2026@FreshY" };

            var isValid = Validator.TryValidateObject(model, new ValidationContext(model), new List<ValidationResult>(), validateAllProperties: true);

            Assert.True(isValid);
        }

    }
}
