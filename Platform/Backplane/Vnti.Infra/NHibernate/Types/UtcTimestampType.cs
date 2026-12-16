using System.Data;
using System.Data.Common;
using NHibernate.Engine;
using NHibernate.SqlTypes;
using NHibernate.UserTypes;
using Vnti.Infra.NHibernate.Drivers;
using Vnti.Infra.NHibernate.Mapping;

namespace Vnti.Infra.NHibernate.Types;

/// <summary>
/// Maps DateTimeOffset to PostgreSQL timestamptz, always in UTC (ADR-010 UTC convention).
/// NHibernate's built-in DateTimeOffsetType casts the provider value, but Npgsql returns timestamptz
/// as a UTC DateTime by default (NHibernate's reader wrapper does not forward GetFieldValue), so the
/// value is converted here and anything that is not UTC is refused.
/// </summary>
public sealed class UtcTimestampType : IUserType
{
    private static readonly SqlType[] Types = [new SqlType(DbType.DateTimeOffset)];

    public SqlType[] SqlTypes => Types;
    public Type ReturnedType => typeof(DateTimeOffset);
    public bool IsMutable => false;

    public new bool Equals(object? x, object? y) => object.Equals(x, y);

    public int GetHashCode(object x) => x.GetHashCode();

    public object? NullSafeGet(DbDataReader rs, string[] names, ISessionImplementor session, object owner)
    {
        var ordinal = rs.GetOrdinal(names[0]);
        return rs.GetValue(ordinal) switch
        {
            DBNull or null => null,
            DateTimeOffset instant => instant.ToUniversalTime(),
            DateTime { Kind: DateTimeKind.Utc } utc => new DateTimeOffset(utc),
            DateTime other => throw new InvalidOperationException($"Expected a UTC timestamptz value, got DateTime with Kind {other.Kind}."),
            var unexpected => throw new InvalidOperationException($"Unexpected timestamptz value type {unexpected.GetType().Name}."),
        };
    }

    public void NullSafeSet(DbCommand cmd, object? value, int index, ISessionImplementor session)
    {
        var parameter = cmd.Parameters[index];
        parameter.Value = value is DateTimeOffset instant ? instant.ToUniversalTime() : DBNull.Value;
    }

    public object? DeepCopy(object? value) => value;

    public object? Replace(object? original, object? target, object? owner) => original;

    public object? Assemble(object? cached, object? owner) => cached;

    public object? Disassemble(object? value) => value;
}
