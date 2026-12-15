using System.Reflection;
using System.Text;
using NHibernate.Cfg.MappingSchema;
using NHibernate.Mapping.ByCode;
using NHibernate.Type;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Authorisations;
using Vnti.Core.Domain.Workflow;

namespace Vnti.Infra.Persistence;

/// <summary>
/// VNTI-owned mapping conventions (ADR-010): snake_case tables and columns, assigned identifiers,
/// strings as PostgreSQL text, append-only entities immutable. Per-entity overrides live here too.
/// </summary>
public static class VntiMappingConventions
{
    /// <summary>Entities whose rows are never updated by the application; the migrations add DB triggers too.</summary>
    private static readonly Type[] AppendOnly =
    [
        typeof(AuditEvent), typeof(ApplicationEvent), typeof(Decision), typeof(WorkflowStepLog),
        typeof(ExternalCheck), typeof(AssessmentFinding), typeof(AuthorisationStatusEvent),
    ];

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
            if (AppendOnly.Contains(type))
            {
                map.Mutable(false);
            }

            // Optimistic concurrency: an int Version column, incremented on every update.
            if (type.GetProperty("Version") is { } versionProperty)
            {
                map.Version(versionProperty, version => version.Column("version"));
            }

            var idIsString = type.GetProperty("Id")?.PropertyType == typeof(string);
            map.Id(id =>
            {
                id.Column(c =>
                {
                    c.Name("id");
                    if (idIsString)
                    {
                        c.SqlType("text");
                    }
                });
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
            else if (type == typeof(DateOnly) || type == typeof(DateOnly?))
            {
                map.Type<DateOnlyAsDateType>();
            }
            else if (type == typeof(decimal) || type == typeof(decimal?))
            {
                map.Column(c => c.SqlType("numeric(18,4)"));
            }
            else if ((Nullable.GetUnderlyingType(type) ?? type).IsEnum)
            {
                // Enums are stored by name, so reordering an enum never changes stored meaning.
                map.Type(typeof(EnumStringType<>).MakeGenericType(Nullable.GetUnderlyingType(type) ?? type), null);
                map.Column(c => c.SqlType("text"));
            }

            map.NotNullable(!IsNullable(member.LocalMember));
        };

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
