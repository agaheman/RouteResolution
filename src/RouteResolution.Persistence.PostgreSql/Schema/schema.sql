-- =============================================================================
-- RouteResolution — PostgreSQL Schema
-- =============================================================================
-- Run this once against your database before starting the application.
-- Idempotent: uses CREATE TABLE IF NOT EXISTS and CREATE INDEX IF NOT EXISTS.
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.route_configurations
(
    id                  BIGSERIAL       PRIMARY KEY,
    subsystem           VARCHAR(100)    NOT NULL,
    downstream_path     VARCHAR(500)    NOT NULL,
    downstream_method   VARCHAR(10)     NOT NULL,
    upstream_path       VARCHAR(500)    NOT NULL,
    upstream_method     VARCHAR(10)     NOT NULL,
    response_type       VARCHAR(100)    NOT NULL DEFAULT 'application/json',
    access_id           BIGINT          NULL,
    segment_count       INT             NOT NULL,   -- pre-computed: path.split('/').length
    variable_count      INT             NOT NULL,   -- pre-computed: count of {param} tokens
    timeout_seconds     INT             NOT NULL DEFAULT 30,
    subsystem_route_id  BIGINT          NOT NULL,
    is_active           BOOLEAN         NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ     NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ     NOT NULL DEFAULT NOW()
);

-- Primary query index: only active routes, ordered for bitmap scan
CREATE INDEX IF NOT EXISTS idx_route_configurations_active
    ON public.route_configurations (is_active, subsystem, downstream_method);

-- Covering index for the hot "active routes" query
CREATE INDEX IF NOT EXISTS idx_route_configurations_active_covering
    ON public.route_configurations (is_active)
    INCLUDE (subsystem, downstream_path, downstream_method,
             upstream_path, upstream_method, response_type,
             access_id, segment_count, variable_count,
             timeout_seconds, subsystem_route_id);

COMMENT ON TABLE  public.route_configurations IS
    'Stores API gateway route configurations loaded by RouteResolution.Persistence.PostgreSql.';
COMMENT ON COLUMN public.route_configurations.segment_count IS
    'Pre-computed path segment count (split by /). Used for O(k) tier-2 bucket lookup.';
COMMENT ON COLUMN public.route_configurations.variable_count IS
    'Pre-computed route-parameter count. 0 = exact route (tier-1), >0 = parameterised (tier-2/3).';

-- =============================================================================
-- Sample seed data (remove / replace in production)
-- =============================================================================

INSERT INTO public.route_configurations
    (subsystem, downstream_path, downstream_method,
     upstream_path,  upstream_method, segment_count, variable_count, subsystem_route_id)
VALUES
    -- Tier 1 — exact
    ('Payments', 'api/payments/orders',          'GET',  'internal/payments/orders',          'GET',  3, 0, 1001),
    ('Payments', 'api/payments/orders',          'POST', 'internal/payments/orders',          'POST', 3, 0, 1002),
    ('Payments', 'api/payments/health',          'GET',  'internal/payments/health',          'GET',  3, 0, 1003),
    ('Catalog',  'api/catalog/products',         'GET',  'internal/catalog/products',         'GET',  3, 0, 2001),
    ('Catalog',  'api/catalog/categories',       'GET',  'internal/catalog/categories',       'GET',  3, 0, 2002),
    ('Identity', 'api/identity/login',           'POST', 'internal/identity/auth/login',      'POST', 3, 0, 3001),
    -- Tier 2 — simple parameterised
    ('Payments', 'api/payments/orders/{orderId:guid}', 'GET',
                 'internal/payments/orders/{orderId}', 'GET',  4, 1, 1010),
    ('Payments', 'api/payments/orders/{orderId:guid}', 'PUT',
                 'internal/payments/orders/{orderId}', 'PUT',  4, 1, 1011),
    ('Catalog',  'api/catalog/products/{productId:int}', 'GET',
                 'internal/catalog/products/{productId}', 'GET', 4, 1, 2010),
    ('Identity', 'api/identity/users/{userId:guid}', 'GET',
                 'internal/identity/users/{userId}',   'GET', 4, 1, 3010)
ON CONFLICT DO NOTHING;
