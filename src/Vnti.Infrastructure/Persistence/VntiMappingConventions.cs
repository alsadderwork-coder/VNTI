using System.Reflection;
using System.Text;
using NHibernate.Cfg.MappingSchema;
using NHibernate.Mapping.ByCode;
using Vnti.Domain.Audit;

namespace Vnti.Infrastructure.Persistence;

/// <summary>
/// VNTI-owned mapping conventions (ADR-010): snake_case tables and columns, assigned identifiers,
/// strings as PostgreSQL text, append-only entities immutable. Per-entity overrides live here too.
/// </summary>
public static class VntiMappingConventions
{
    public static HbmMapping Compile(IReadOnlyList<Type> entityTypes)
    {
        var entitySet = entityTypes.ToHashSet();
        var mapper = new ConventionModelMapper();

        mapper.IsEntity((type, _) => entitySet.Contains(type));
        mapper.IsRootEntity((type, _) => entitySet.Contains(type));
        mapper.IsPersistentId((member, _) => member.Name == "Id");
        mapper.IsVersion((member, _) => member.Name == "Version");

        mapper.BeforeMapClass += (_, type, map) =>
        {
            map.Table(ToSnakeCase(type.Name));
            map.Id(id =>
            {
                id.Column("id");
                id.Generator(Generators.Assigned);
            });
        };

        mapper.BeforeMapProperty += (_, member, map) =>
        {
            map.Column(ToSnakeCase(member.LocalMember.Name));
            var type = GetMemberType(member.LocalMember);
            if (type == typeof(string))
            {
                map.Column(c => c.SqlType("text"));
            }
            else if (type == typeof(DateTimeOffset) || type == typeof(DateTimeOffset?))
            {
                map.Type<UtcTimestampType>();
            }

            map.NotNullable(!IsNullable(member.LocalMember));
        };

        // Per-entity overrides.
        mapper.Class<AuditEvent>(map => map.Mutable(false));

        return mapper.CompileMappingFor(entityTypes);
    }

    public static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private static Type GetMemberType(MemberInfo member) => member switch
    {
        PropertyInfo property => property.PropertyType,
        FieldInfo field => field.FieldType,
        _ => typeof(object),
    };

    private static bool IsNullable(MemberInfo member)
    {
        if (member is not PropertyInfo property)
        {
            return true;
        }

        if (property.PropertyType.IsValueType)
        {
            return Nullable.GetUnderlyingType(property.PropertyType) is not null;
        }

        return new NullabilityInfoContext().Create(property).ReadState != NullabilityState.NotNull;
    }
}
