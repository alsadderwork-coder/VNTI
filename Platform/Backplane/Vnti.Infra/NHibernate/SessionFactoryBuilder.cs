using NHibernate;
using NHibernate.Cfg;
using NHibernate.Driver;
using NHibernate.Mapping.ByCode;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate.Drivers;
using Vnti.Infra.NHibernate.Mapping;

namespace Vnti.Infra.NHibernate;

/// <summary>
/// Builds the NHibernate configuration for one store. A host builds one factory per store it owns:
/// one for a node, two for the home (home and vault). No SchemaUpdate or SchemaExport (ADR-010).
/// </summary>
public static class SessionFactoryBuilder
{
    public static Configuration BuildConfiguration(StoreKind store, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var configuration = new Configuration();
        configuration.DataBaseIntegration(db =>
        {
            db.Dialect<VntiPostgreSqlDialect>();
            db.Driver<NpgsqlDriver>();
            db.ConnectionString = connectionString;
            db.LogSqlInConsole = false;
            db.SchemaAction = SchemaAutoAction.Validate;
        });
        configuration.AddMapping(VntiMappingConventions.Compile(StoreEntities.For(store)));
        return configuration;
    }

    /// <summary>The generated hbm XML for a store, committed as a snapshot and compared in CI.</summary>
    public static string ExportMappingXml(StoreKind store) =>
        VntiMappingConventions.Compile(StoreEntities.For(store)).AsString();

    /// <param name="searchSync">ADR-045: record changes of searchable entities for the search sync (OpenSearch:IsEnabled).</param>
    public static ISessionFactory Build(StoreKind store, string connectionString, bool searchSync = false)
    {
        try
        {
            var configuration = BuildConfiguration(store, connectionString);
            if (searchSync)
            {
                Interceptors.SearchSyncListener.Register(configuration, store);
            }

            var factory = configuration.BuildSessionFactory();
            if (searchSync)
            {
                Interceptors.SearchSyncListener.MarkEnabled(factory, store);
            }

            return factory;
        }
        catch (SchemaValidationException e)
        {
            throw new InvalidOperationException(
                $"The {store} database does not match the NHibernate mappings; run the migrations or add one. {string.Join("; ", e.ValidationErrors)}", e);
        }
    }
}
