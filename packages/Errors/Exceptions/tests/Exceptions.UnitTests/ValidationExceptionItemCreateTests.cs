// <copyright file="ValidationExceptionItemCreateTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Errors.Exceptions.Models;

namespace Exceptions.UnitTests;

public sealed class ValidationExceptionItemCreateTests
{
    [Fact]
    public void Create_ValidFields_StoresThemAndTrimsTheCode()
    {
        var item = ValidationExceptionItem.Create("Email", "Email is invalid.", " validation.email ", "x");

        item.PropertyName.Should().Be("Email");
        item.Message.Should().Be("Email is invalid.");
        item.ErrorCode.Should().Be("validation.email");
        item.AttemptedValue.Should().Be("x");
    }

    [Fact]
    public void Create_OptionalFieldsOmitted_AreNull()
    {
        var item = ValidationExceptionItem.Create("Name", "Name is required.");

        item.ErrorCode.Should().BeNull();
        item.AttemptedValue.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankPropertyName_IsRejected(string? propertyName)
    {
        var act = () => ValidationExceptionItem.Create(propertyName!, "Message.");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankMessage_IsRejected(string? message)
    {
        var act = () => ValidationExceptionItem.Create("Name", message!);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankErrorCode_IsRejected_ButNullIsAllowed(string errorCode)
    {
        var blank = () => ValidationExceptionItem.Create("Name", "Message.", errorCode);

        blank.Should().Throw<ArgumentException>().WithParameterName(nameof(errorCode));
        ValidationExceptionItem.Create("Name", "Message.", null).ErrorCode.Should().BeNull();
    }

    [Fact]
    public void TheConstructor_StaysCompatible_AndStillAcceptsBlankFields()
    {
        var item = new ValidationExceptionItem(string.Empty, string.Empty);

        item.PropertyName.Should().BeEmpty();
    }
}
