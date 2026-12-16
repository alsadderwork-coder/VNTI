using System.Data;
using NHibernate.Dialect;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Infra.NHibernate.Drivers;

/// <summary>
/// PostgreSQL dialect with DateTimeOffset registered. NHibernate's PostgreSQL83Dialect has no column
/// type for DbType.DateTimeOffset; VNTI stores every instant as UTC timestamptz (ADR-010 UTC convention).
/// </summary>
public class VntiPostgreSqlDialect : PostgreSQL83Dialect
{
    public VntiPostgreSqlDialect()
    {
        RegisterColumnType(DbType.DateTimeOffset, "timestamptz");
    }
}
