using System.Security.Cryptography;
using System.Text;
using VetPass.API.Shared.Domain.Exceptions;

namespace VetPass.API.Experimentation.Domain.Model.ValueObjects;

/// <summary>
/// Identifier of the person behind an event or an assignment, without the
/// identifier the rest of the platform knows them by (section 8.2.8). It is a
/// hash of that identifier: always the same for the same person, so that the
/// events of a person can be related to each other and to their condition,
/// but a row of the events alone does not point to a profile or a client.
///
/// It is a pseudonym, not an anonymisation: whoever can read the tables of
/// the platform can compute it again from the identifiers. The privacy it
/// gives is that the events carry no name, e-mail, document or clinical data.
///
/// The owner of a pet is identified by their client, not by their account:
/// the clinic gives access to a client who has no account yet, and that is
/// the moment EXP01 assigns its condition (section 8.2.4).
/// </summary>
public sealed record Pseudonym
{
    /// <summary>32 hexadecimal characters: the first 128 bits of the hash.</summary>
    public const int Length = 32;

    public string Value { get; }

    private Pseudonym(string value) => Value = value;

    public static Pseudonym ForOwner(Guid clientId) => Of("owner", clientId);

    public static Pseudonym ForStaff(Guid userId) => Of("staff", userId);

    /// <summary>A visitor of the landing page, identified by a random value kept in their browser.</summary>
    public static Pseudonym ForVisitor(Guid visitorId) => Of("visitor", visitorId);

    /// <summary>A pseudonym already computed, as it is read back from the database.</summary>
    public static Pseudonym FromValue(string value)
    {
        if (value.Length != Length || !value.All(char.IsAsciiHexDigitLower))
            throw new InvalidPseudonymException();

        return new Pseudonym(value);
    }

    public override string ToString() => Value;

    // El tipo de sujeto entra en el hash: un cliente y un usuario con el mismo
    // identificador —imposible con GUID aleatorios, pero no garantizado— no
    // comparten seudónimo.
    private static Pseudonym Of(string kind, Guid id)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"vetpass:{kind}:{id:D}"));
        return new Pseudonym(Convert.ToHexStringLower(hash.AsSpan(0, Length / 2)));
    }
}

public class InvalidPseudonymException()
    : InvalidDomainDataException($"Un seudónimo tiene {Pseudonym.Length} caracteres hexadecimales en minúscula.")
{
    public override string Code => "invalid-pseudonym";
}
