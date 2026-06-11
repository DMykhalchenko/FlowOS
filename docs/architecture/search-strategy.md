# Search Strategy

Trace ID: TRC-SEARCH-STRATEGY-001

## MVP Approach

- PostgreSQL full-text search as primary search technology.

## Searchable Entities

- clients
- schedule/classes
- products
- selected reporting views

## Rules

- tenant-scoped search by default
- relevance tuning per context
- avoid exposing cross-tenant data via search

## Future Criteria for External Search Engine

Consider external engine only if:
- query complexity exceeds PostgreSQL practical limits
- relevance/latency requirements cannot be met
- operations budget and team capacity allow extra infrastructure

## MVP Constraint

- do not introduce Elasticsearch/OpenSearch/Meilisearch in MVP
