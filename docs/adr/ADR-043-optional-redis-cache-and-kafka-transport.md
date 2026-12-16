# ADR-043: Optional Redis cache and Kafka transport, each behind a configuration switch

Status: Accepted for implementation (Ahmad, 16 December 2026: "add them, and make them over config key, I will turn it off on demo and on at the production, follow the best performance"; Kafka client chosen on a decision card at 05:10 UTC: "MassTransit 8, AMAN's version"); built
Date: 16 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-025 (no Kafka or Redis in the pilot), ADR-011 (Kafka through Confluent.Kafka directly)

## Context

ADR-025 kept the pilot on PostgreSQL only and named the point where Kafka replaces the in-process dispatch of local outbox messages. Production deployments run several replicas per country. Three in-process caches (active country settings, adapter settings, and nothing for the home catalogue) either expire on a timer per replica or hit the database on every traveller page. AMAN, the reference platform, uses FusionCache with Redis as second level and backplane, and MassTransit 8 with the Kafka rider, both switchable by configuration.

## Decision

1. **Cache.** Every deployment has one FusionCache. In memory only when `Redis:IsEnabled` is false (the demo). With it true, Redis is the second level (shared by replicas, warm after a restart) and the backplane (a removal on one replica reaches every replica). One `ConnectionMultiplexer` serves both. Settings keep AMAN's names: `Redis:IsEnabled`, `ConnectionString`, `DatabaseNumber`, `Username`, `Password`. Keys are prefixed `vnti:<deployment>:` and the backplane channel is per deployment, so deployments may share a Redis server in development.
2. **What is cached.** Only data that is the same for every caller and changes through an audited action: the active country settings (1 minute), adapter settings (10 seconds), the home's current catalogue and country profiles (5 minutes). The action that changes them removes the entry after its transaction commits (`UnitOfWork.AfterCommit`), never before. Traveller records, applications, decisions, authorisation status and revocation are never cached.
3. **Cache behaviour for speed.** Fail-safe for one hour (serve the last good value if the store is down), eager refresh at 90% of the duration, Redis soft timeout 250 ms and hard timeout 2 s, Redis writes and backplane notices in the background, circuit breaker 2 s. Loads open their own stateless session because a background refresh can outlive the request.
4. **Kafka.** With `Kafka:Enabled` true, the outbox relay produces local messages to the deployment's topic `<TopicPrefix>.<deployment>.local` instead of calling the dispatcher, the whole batch concurrently, keyed by correlation id so one application's messages stay in order. MassTransit 8 hosts the Kafka rider on an in-memory bus (as in AMAN); the consumer group `<GroupId>.<deployment>` applies each message through the same dispatcher and inbox, so a message is applied once whichever path carried it, and Kafka can be switched on or off with messages in flight. The producer is idempotent (acks all). The topic is created if missing with `Kafka:Partitions` and `Kafka:ReplicationFactor`. Settings keep AMAN's names (`Enabled`, `BootstrapServers`, `GroupId`, `TopicPrefix`, `RetryCount`, `RetryBaseDelaySeconds`, `ConcurrencyLimit`) plus partitions, replication and SASL.
5. **Failure.** The consumer retries with exponential backoff `RetryCount` times; then the message goes back to its outbox row with the relay's backoff, and the relay parks it after 50 attempts as before. A failing handler never blocks a partition and nothing is lost. A local message over 900,000 characters is applied in process (Kafka's default limit is 1 MB).
6. **Outbox first.** Unlike AMAN's publish-first with an outbox fallback, VNTI writes the outbox row in the business transaction and produces after commit. Cross-country messages stay signed HTTPS envelopes (ADR-011, ADR-023): Kafka carries only a deployment's own local messages.
7. **Health.** `/health` stays the liveness and readiness probe. `/health/ready` reports Redis (degraded, not unhealthy, when unreachable) and the MassTransit bus for monitoring.
8. **Licence.** MassTransit is pinned to the 8.x line (8.5.13), the last open-source line; its maintainers announced security updates for v8 through 2026 and a commercial licence for v9. An architecture test fails on any MassTransit version other than 8 and on MassTransit references from Core, Infra, Federation, Credentials or the workflow endpoints.

## Consequences

The demo needs PostgreSQL only, as before. Production adds a Redis and a Kafka per country (Helm values `redis` and `kafka` in the environment file; credentials in the country's env secret). Before 2027 the MassTransit dependency needs a decision: buy v9, stay on v8 without security fixes, or move to Confluent.Kafka directly behind the same outbox (the transport is about 150 lines and handlers do not change).

## Alternatives considered

Confluent.Kafka directly (recommended on the card, not chosen): no licence horizon, fewer dependencies. MassTransit 9: commercial. Redis without FusionCache (IDistributedCache only): no memory level, no backplane, no fail-safe. Caching traveller or decision data: rejected, every read must see the committed state.
