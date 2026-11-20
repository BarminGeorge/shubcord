using app.Application.Errors;
using app.Infrastructure.Persistence;
using FluentResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class PersistenceExceptionTranslatorTests
{
    [Test]
    public void Translate_UniqueViolation_MapsKnownConstraint()
    {
        var postgresException = new PostgresException(
            "duplicate key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "ux_invite_code");
        var exception = new DbUpdateException("save failed", postgresException);

        var error = PersistenceExceptionTranslator.Translate(exception) as PersistenceConflictError;

        Assert.That(error, Is.Not.Null);
        Assert.That(error!.Constraint, Is.EqualTo(PersistenceConstraint.InviteCode));
    }

    [Test]
    public void Translate_UniqueViolation_UnknownConstraintMapsToOther()
    {
        var postgresException = new PostgresException(
            "duplicate key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "unknown_constraint");
        var exception = new DbUpdateException("save failed", postgresException);

        var error = PersistenceExceptionTranslator.Translate(exception) as PersistenceConflictError;

        Assert.That(error, Is.Not.Null);
        Assert.That(error!.Constraint, Is.EqualTo(PersistenceConstraint.Other));
    }

    [Test]
    public void Translate_ConcurrencyConflict_MapsError()
    {
        var exception = new DbUpdateConcurrencyException("save failed");

        var error = PersistenceExceptionTranslator.Translate(exception);

        Assert.That(error, Is.TypeOf<ConcurrencyConflictError>());
    }

    [Test]
    public void Translate_UnknownException_ReturnsNull()
    {
        var error = PersistenceExceptionTranslator.Translate(
            new InvalidOperationException("unexpected"));

        Assert.That(error, Is.Null);
    }
}
