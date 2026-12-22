namespace Chiga.Core;

public sealed record TenantMigration(int Version, string Name, string[] Tables, string Sql);

/// <summary>
/// The tenant Durable Object's schema. Migrations are appended in order and
/// never rewritten; the runner applies each pending migration once and records
/// it in schema_migrations. Every migration is idempotent so a retry after a
/// partial attempt is safe without explicit SQL transactions (which the
/// Durable Object SQLite API does not allow).
/// </summary>
public static class TenantMigrations
{
    public const string SchemaTableSql = """
        CREATE TABLE IF NOT EXISTS schema_migrations (
            version INTEGER PRIMARY KEY,
            name TEXT NOT NULL,
            applied_at TEXT NOT NULL
        )
        """;

    public static readonly IReadOnlyList<TenantMigration> All = new TenantMigration[]
    {
        new(1, "tenant_meta", new[] { "tenant_meta" }, """
            CREATE TABLE IF NOT EXISTS tenant_meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                updated_at TEXT NOT NULL
            )
            """),
        new(2, "audit_events", new[] { "audit_events" }, """
            CREATE TABLE IF NOT EXISTS audit_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                kind TEXT NOT NULL,
                payload TEXT NOT NULL,
                created_at TEXT NOT NULL
            )
            """),
        new(3, "backup_checks", new[] { "backup_checks" }, """
            CREATE TABLE IF NOT EXISTS backup_checks (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                kind TEXT NOT NULL,
                object_key TEXT NOT NULL,
                checked_at TEXT NOT NULL,
                ok INTEGER NOT NULL
            )
            """),
        new(4, "access", new[]
        {
            "access_users",
            "access_roles",
            "access_role_grants",
            "access_user_roles",
            "access_sessions",
        }, """
            CREATE TABLE IF NOT EXISTS access_users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                login TEXT NOT NULL UNIQUE COLLATE NOCASE,
                password_hash TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS access_roles (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                description TEXT NOT NULL,
                is_system INTEGER NOT NULL DEFAULT 0,
                sort_order INTEGER NOT NULL DEFAULT 100,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS access_role_grants (
                role_name TEXT NOT NULL COLLATE NOCASE,
                permission TEXT NOT NULL,
                granted_at TEXT NOT NULL,
                PRIMARY KEY (role_name, permission)
            );
            CREATE TABLE IF NOT EXISTS access_user_roles (
                user_id INTEGER NOT NULL,
                role_name TEXT NOT NULL COLLATE NOCASE,
                assigned_at TEXT NOT NULL,
                PRIMARY KEY (user_id, role_name)
            );
            CREATE TABLE IF NOT EXISTS access_sessions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL,
                token_hash TEXT NOT NULL UNIQUE,
                csrf_token TEXT NOT NULL,
                device TEXT NOT NULL,
                created_at TEXT NOT NULL,
                expires_at TEXT NOT NULL,
                revoked_at TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_access_sessions_token
                ON access_sessions(token_hash);
            """),
        new(5, "fixture_day", new[]
        {
            "fixture_days",
            "fixture_runs",
            "fixture_trips",
            "fixture_debtors",
        }, """
            CREATE TABLE IF NOT EXISTS fixture_days (
                business_date TEXT PRIMARY KEY,
                fixture TEXT NOT NULL,
                fixture_version INTEGER NOT NULL,
                currency TEXT NOT NULL,
                loaded_at TEXT NOT NULL,
                produced_bags INTEGER NOT NULL,
                sold_bags INTEGER NOT NULL,
                returned_bags INTEGER NOT NULL,
                rejected_bags INTEGER NOT NULL,
                with_rider_bags INTEGER NOT NULL,
                undispatched_bags INTEGER NOT NULL,
                bags_difference INTEGER NOT NULL,
                value_loaded_minor INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                momo_confirmed_minor INTEGER NOT NULL,
                credit_invoiced_minor INTEGER NOT NULL,
                unsold_value_minor INTEGER NOT NULL,
                accounted_minor INTEGER NOT NULL,
                variance_minor INTEGER NOT NULL,
                money_difference INTEGER NOT NULL,
                in_stock_minor INTEGER NOT NULL,
                in_cash_minor INTEGER NOT NULL,
                in_debt_minor INTEGER NOT NULL,
                debtors_total_minor INTEGER NOT NULL,
                closing_depot_bags INTEGER NOT NULL,
                revenue_minor INTEGER NOT NULL,
                cogs_minor INTEGER NOT NULL,
                gross_minor INTEGER NOT NULL,
                net_minor INTEGER NOT NULL,
                gross_margin_percent REAL NOT NULL,
                momo_wallets_total INTEGER NOT NULL,
                momo_wallets_reconciled INTEGER NOT NULL,
                cash_boxes_counted INTEGER NOT NULL,
                cash_boxes_total INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS fixture_runs (
                business_date TEXT NOT NULL,
                run_no TEXT NOT NULL,
                batch TEXT NOT NULL,
                machine TEXT NOT NULL,
                shift TEXT NOT NULL,
                produced INTEGER NOT NULL,
                rejected INTEGER NOT NULL,
                good_bags INTEGER NOT NULL,
                film_grams_per_bag REAL NOT NULL,
                total_run_cost_minor INTEGER NOT NULL,
                cost_per_good_bag_minor REAL NOT NULL,
                expiry_date TEXT NOT NULL,
                film_consumed_kg REAL NOT NULL,
                wip_kg REAL NOT NULL,
                film_value_minor INTEGER NOT NULL,
                PRIMARY KEY (business_date, run_no)
            );
            CREATE TABLE IF NOT EXISTS fixture_trips (
                business_date TEXT NOT NULL,
                trip_no TEXT NOT NULL,
                rider TEXT NOT NULL,
                vehicle TEXT NOT NULL,
                vehicle_type TEXT NOT NULL,
                route_name TEXT NOT NULL,
                route_version INTEGER NOT NULL,
                trips INTEGER NOT NULL,
                stops_planned INTEGER NOT NULL,
                stops_served INTEGER NOT NULL,
                stops_skipped INTEGER NOT NULL,
                loaded_bags INTEGER NOT NULL,
                sold_bags INTEGER NOT NULL,
                returned_bags INTEGER NOT NULL,
                value_loaded_minor INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                momo_minor INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                unsold_value_minor INTEGER NOT NULL,
                variance_minor INTEGER NOT NULL,
                variance_reason TEXT NOT NULL,
                settled_at TEXT NOT NULL,
                owner_approved_by TEXT NOT NULL,
                variance_note TEXT NOT NULL,
                PRIMARY KEY (business_date, trip_no)
            );
            CREATE TABLE IF NOT EXISTS fixture_debtors (
                business_date TEXT NOT NULL,
                customer TEXT NOT NULL,
                currency TEXT NOT NULL,
                current_minor INTEGER NOT NULL,
                days_1_to_30_minor INTEGER NOT NULL,
                days_31_to_60_minor INTEGER NOT NULL,
                days_61_to_90_minor INTEGER NOT NULL,
                over_90_minor INTEGER NOT NULL,
                total_minor INTEGER NOT NULL,
                oldest_due_date TEXT NOT NULL,
                limit_minor INTEGER NOT NULL,
                available_minor INTEGER NOT NULL,
                invoice TEXT NOT NULL,
                type TEXT NOT NULL,
                PRIMARY KEY (business_date, customer)
            );
            """),
        new(6, "configuration", new[]
        {
            "configuration_settings",
            "configuration_retention_policies",
            "configuration_product_lines",
            "configuration_products",
            "configuration_price_items",
            "money_accounts",
        }, """
            CREATE TABLE IF NOT EXISTS configuration_settings (
                key TEXT NOT NULL,
                effective_from TEXT NOT NULL,
                value TEXT NOT NULL,
                authority TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (key, effective_from)
            );
            CREATE TABLE IF NOT EXISTS configuration_retention_policies (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                record_class TEXT NOT NULL,
                period_months INTEGER,
                effective_from TEXT NOT NULL,
                authority TEXT,
                note TEXT,
                set_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_retention_class
                ON configuration_retention_policies(record_class, effective_from, id);
            CREATE TABLE IF NOT EXISTS configuration_product_lines (
                code TEXT PRIMARY KEY,
                atomic_unit TEXT NOT NULL,
                units_per_sellable INTEGER NOT NULL,
                unit_volume_ml INTEGER NOT NULL,
                returnable INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS configuration_products (
                sku TEXT PRIMARY KEY,
                line_code TEXT NOT NULL,
                name TEXT NOT NULL,
                volume_ml INTEGER NOT NULL,
                shelf_life_days INTEGER NOT NULL,
                tax_rate_code TEXT,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS configuration_price_items (
                sku TEXT NOT NULL,
                customer_tier TEXT NOT NULL,
                scope TEXT NOT NULL,
                effective_from TEXT NOT NULL,
                effective_to TEXT,
                price_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (sku, customer_tier, scope, effective_from)
            );
            CREATE TABLE IF NOT EXISTS money_accounts (
                code TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                kind TEXT NOT NULL,
                msisdn TEXT,
                float_target_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            """),
        new(7, "pricing_tax_credit", new[]
        {
            "configuration_price_actors",
            "configuration_tax_rates",
            "configuration_tax_rate_parts",
            "configuration_credit_terms",
        }, """
            CREATE TABLE IF NOT EXISTS configuration_price_actors (
                sku TEXT NOT NULL,
                customer_tier TEXT NOT NULL,
                scope TEXT NOT NULL,
                effective_from TEXT NOT NULL,
                created_by TEXT NOT NULL,
                PRIMARY KEY (sku, customer_tier, scope, effective_from)
            );
            CREATE INDEX IF NOT EXISTS idx_price_items_window
                ON configuration_price_items(sku, customer_tier, scope, effective_from, effective_to);
            CREATE TABLE IF NOT EXISTS configuration_tax_rates (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                line_code TEXT NOT NULL,
                base TEXT NOT NULL,
                effective_from TEXT NOT NULL,
                effective_to TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_tax_rates_line
                ON configuration_tax_rates(line_code, effective_from, id);
            CREATE TABLE IF NOT EXISTS configuration_tax_rate_parts (
                rate_id INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                name TEXT NOT NULL,
                percent TEXT NOT NULL,
                amount_type TEXT NOT NULL,
                direction TEXT NOT NULL,
                inclusive INTEGER NOT NULL DEFAULT 0,
                posting_key TEXT NOT NULL,
                base TEXT NOT NULL,
                fixed_amount_minor INTEGER,
                fixed_amount_currency TEXT,
                PRIMARY KEY (rate_id, seq)
            );
            CREATE TABLE IF NOT EXISTS configuration_credit_terms (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                customer TEXT NOT NULL,
                limit_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                days INTEGER NOT NULL,
                approved_by TEXT NOT NULL,
                effective_from TEXT NOT NULL,
                note TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_credit_terms_customer
                ON configuration_credit_terms(customer, effective_from, id);
            """),
        new(8, "dispatch_masters", new[]
        {
            "dispatch_customers",
            "dispatch_vehicles",
            "dispatch_riders",
            "dispatch_routes",
            "dispatch_route_versions",
            "dispatch_route_stops",
            "dispatch_trip_snapshots",
            "dispatch_trip_snapshot_stops",
        }, """
            CREATE TABLE IF NOT EXISTS dispatch_customers (
                code TEXT PRIMARY KEY COLLATE NOCASE,
                name TEXT NOT NULL,
                area TEXT NOT NULL,
                phone TEXT,
                type TEXT NOT NULL,
                tier TEXT NOT NULL,
                credit_limit_minor INTEGER NOT NULL,
                credit_days INTEGER NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS dispatch_vehicles (
                plate TEXT PRIMARY KEY COLLATE NOCASE,
                type TEXT NOT NULL,
                capacity_bags INTEGER NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS dispatch_riders (
                code TEXT PRIMARY KEY COLLATE NOCASE,
                name TEXT NOT NULL,
                phone TEXT NOT NULL DEFAULT '',
                account_login TEXT COLLATE NOCASE UNIQUE,
                active INTEGER NOT NULL DEFAULT 1,
                inactive_reason TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS dispatch_routes (
                name TEXT PRIMARY KEY COLLATE NOCASE,
                weekday TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS dispatch_route_versions (
                route_name TEXT NOT NULL COLLATE NOCASE,
                version INTEGER NOT NULL,
                rider_code TEXT NOT NULL COLLATE NOCASE,
                vehicle_plate TEXT NOT NULL COLLATE NOCASE,
                effective_from TEXT NOT NULL,
                effective_to TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (route_name, version)
            );
            CREATE TABLE IF NOT EXISTS dispatch_route_stops (
                route_name TEXT NOT NULL COLLATE NOCASE,
                version INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                default_bags INTEGER NOT NULL,
                PRIMARY KEY (route_name, version, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_route_stops_customer
                ON dispatch_route_stops(customer_code, route_name, version);
            CREATE TABLE IF NOT EXISTS dispatch_trip_snapshots (
                trip_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                route_name TEXT NOT NULL,
                route_version INTEGER NOT NULL,
                rider_code TEXT NOT NULL,
                rider_name TEXT NOT NULL,
                vehicle_plate TEXT NOT NULL,
                vehicle_type TEXT NOT NULL,
                vehicle_capacity_bags INTEGER NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_trip_snapshots_rider
                ON dispatch_trip_snapshots(rider_code);
            CREATE TABLE IF NOT EXISTS dispatch_trip_snapshot_stops (
                trip_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL,
                customer_name TEXT NOT NULL,
                default_bags INTEGER NOT NULL,
                PRIMARY KEY (trip_no, seq)
            );
            """),
        new(9, "production_runs", new[]
        {
            "production_runs",
            "production_run_transitions",
            "production_material_issues",
            "production_material_issue_lines",
        }, """
            CREATE TABLE IF NOT EXISTS production_runs (
                run_no TEXT PRIMARY KEY COLLATE NOCASE,
                batch_code TEXT NOT NULL COLLATE NOCASE UNIQUE,
                business_date TEXT NOT NULL,
                machine TEXT NOT NULL,
                shift TEXT NOT NULL,
                operator_name TEXT NOT NULL,
                product_sku TEXT NOT NULL,
                product_name TEXT NOT NULL,
                shelf_life_days INTEGER NOT NULL,
                expiry_date TEXT NOT NULL,
                water_source TEXT NOT NULL,
                water_drawn_litres TEXT,
                bags_produced INTEGER NOT NULL,
                bags_rejected INTEGER NOT NULL,
                status TEXT NOT NULL,
                submitted_at TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_production_runs_date
                ON production_runs(business_date, run_no);
            CREATE TABLE IF NOT EXISTS production_run_transitions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                run_no TEXT NOT NULL COLLATE NOCASE,
                from_status TEXT,
                to_status TEXT NOT NULL,
                moved_by TEXT NOT NULL,
                moved_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_production_transitions_run
                ON production_run_transitions(run_no, id);
            CREATE TABLE IF NOT EXISTS production_material_issues (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                run_no TEXT NOT NULL COLLATE NOCASE,
                from_location TEXT NOT NULL,
                to_location TEXT NOT NULL,
                business_date TEXT NOT NULL,
                issued_by TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_material_issues_run
                ON production_material_issues(run_no, business_date);
            CREATE TABLE IF NOT EXISTS production_material_issue_lines (
                doc_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                material TEXT NOT NULL,
                lot TEXT NOT NULL,
                unit TEXT NOT NULL,
                issued_quantity TEXT NOT NULL,
                consumed_quantity TEXT NOT NULL,
                returned_quantity TEXT NOT NULL,
                wip_quantity TEXT NOT NULL,
                unit_cost_minor INTEGER NOT NULL,
                value_minor INTEGER NOT NULL,
                PRIMARY KEY (doc_no, seq)
            );
            """),
        new(10, "production_costing", new[]
        {
            "configuration_rate_cards",
            "production_run_cost_lines",
            "production_reject_reasons",
            "production_run_rejects",
        }, """
            CREATE TABLE IF NOT EXISTS configuration_rate_cards (
                code TEXT NOT NULL COLLATE NOCASE,
                effective_from TEXT NOT NULL,
                effective_to TEXT,
                unit TEXT NOT NULL,
                rate_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (code, effective_from)
            );
            CREATE INDEX IF NOT EXISTS idx_rate_cards_code
                ON configuration_rate_cards(code, effective_from);
            CREATE TABLE IF NOT EXISTS production_run_cost_lines (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                run_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                kind TEXT NOT NULL,
                quantity TEXT NOT NULL,
                unit TEXT NOT NULL,
                rate_minor INTEGER NOT NULL,
                amount_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                rate_card_code TEXT,
                rate_card_from TEXT,
                material_issue_doc TEXT,
                material_issue_seq INTEGER,
                lot TEXT,
                source TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_run_cost_lines_run
                ON production_run_cost_lines(run_no, id);
            CREATE TABLE IF NOT EXISTS production_reject_reasons (
                code TEXT PRIMARY KEY COLLATE NOCASE,
                label TEXT NOT NULL,
                counts_as_loss INTEGER NOT NULL DEFAULT 1,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_by TEXT,
                updated_at TEXT
            );
            CREATE TABLE IF NOT EXISTS production_run_rejects (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                run_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                code TEXT NOT NULL,
                label TEXT NOT NULL,
                bags INTEGER NOT NULL,
                note TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_run_rejects_run
                ON production_run_rejects(run_no, seq);
            """),
        new(11, "qa_release", new[]
        {
            "production_qc_specs",
            "production_qc_spec_tests",
            "production_qa_decisions",
            "production_qa_checks",
        }, """
            CREATE TABLE IF NOT EXISTS production_qc_specs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                product_sku TEXT NOT NULL COLLATE NOCASE UNIQUE,
                product_name TEXT NOT NULL,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                correction_note TEXT,
                corrected_at TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_by TEXT,
                updated_at TEXT
            );
            CREATE TABLE IF NOT EXISTS production_qc_spec_tests (
                spec_id INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                method TEXT NOT NULL,
                limit_text TEXT NOT NULL,
                block TEXT NOT NULL,
                incubation_hours INTEGER,
                PRIMARY KEY (spec_id, seq)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS idx_qc_spec_tests_code
                ON production_qc_spec_tests(spec_id, code COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS production_qa_decisions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                run_no TEXT NOT NULL COLLATE NOCASE,
                result TEXT NOT NULL,
                status TEXT NOT NULL,
                sample_ref TEXT NOT NULL,
                sample_taken_at TEXT NOT NULL,
                qc_spec_code TEXT NOT NULL,
                qc_spec_name TEXT NOT NULL,
                reason_code TEXT,
                reason_label TEXT,
                note TEXT,
                expiry_date TEXT NOT NULL,
                decided_at TEXT NOT NULL,
                decided_by TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_qa_decisions_run
                ON production_qa_decisions(run_no, id);
            CREATE TABLE IF NOT EXISTS production_qa_checks (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                decision_id INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                method TEXT NOT NULL,
                limit_text TEXT NOT NULL,
                block TEXT NOT NULL,
                outcome TEXT NOT NULL,
                result TEXT,
                due_at TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_qa_checks_decision
                ON production_qa_checks(decision_id, seq);
            """),
        new(12, "batch_traceability", new[]
        {
            "production_batches",
            "production_batch_allocations",
            "production_recalls",
            "production_recall_notices",
        }, """
            CREATE TABLE IF NOT EXISTS production_batches (
                batch_code TEXT PRIMARY KEY COLLATE NOCASE,
                run_no TEXT NOT NULL UNIQUE COLLATE NOCASE,
                product_sku TEXT NOT NULL,
                product_name TEXT NOT NULL,
                good_bags INTEGER NOT NULL,
                cost_per_good_bag_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                expiry_date TEXT NOT NULL,
                shelf_life_days INTEGER NOT NULL,
                released_at TEXT NOT NULL,
                released_by TEXT NOT NULL,
                film_lot TEXT,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_batches_expiry
                ON production_batches(expiry_date, batch_code);
            CREATE TABLE IF NOT EXISTS production_batch_allocations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_code TEXT NOT NULL COLLATE NOCASE,
                kind TEXT NOT NULL,
                bags INTEGER NOT NULL,
                trip_no TEXT,
                stop_seq INTEGER,
                customer_code TEXT COLLATE NOCASE,
                customer_name TEXT,
                vehicle_plate TEXT,
                rider_name TEXT,
                documents TEXT,
                value_minor INTEGER,
                occurred_on TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_batch_allocations_batch
                ON production_batch_allocations(batch_code, id);
            CREATE INDEX IF NOT EXISTS idx_batch_allocations_stop
                ON production_batch_allocations(batch_code, trip_no, stop_seq, kind);
            CREATE TABLE IF NOT EXISTS production_recalls (
                recall_no TEXT PRIMARY KEY COLLATE NOCASE,
                batch_code TEXT NOT NULL UNIQUE COLLATE NOCASE,
                run_no TEXT NOT NULL COLLATE NOCASE,
                reason TEXT NOT NULL,
                status TEXT NOT NULL,
                good_bags INTEGER NOT NULL,
                delivered_bags INTEGER NOT NULL,
                depot_bags INTEGER NOT NULL,
                vehicle_bags INTEGER NOT NULL,
                quarantined_bags INTEGER NOT NULL,
                wasted_bags INTEGER NOT NULL,
                cost_per_good_bag_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                raised_on TEXT NOT NULL,
                raised_at TEXT NOT NULL,
                raised_by TEXT NOT NULL,
                closed_at TEXT,
                closed_by TEXT,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_recalls_batch
                ON production_recalls(batch_code, recall_no);
            CREATE TABLE IF NOT EXISTS production_recall_notices (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                recall_no TEXT NOT NULL COLLATE NOCASE,
                stop_id INTEGER NOT NULL,
                outcome TEXT NOT NULL,
                bags INTEGER,
                note TEXT,
                noted_at TEXT NOT NULL,
                noted_by TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_recall_notices_recall
                ON production_recall_notices(recall_no, id);
            CREATE INDEX IF NOT EXISTS idx_recall_notices_stop
                ON production_recall_notices(recall_no, stop_id, id);
            INSERT INTO production_batches(
                batch_code, run_no, product_sku, product_name, good_bags,
                cost_per_good_bag_minor, currency, expiry_date, shelf_life_days,
                released_at, released_by, film_lot, created_at)
            SELECT
                r.batch_code, r.run_no, r.product_sku, r.product_name,
                r.bags_produced - r.bags_rejected,
                CASE WHEN r.bags_produced - r.bags_rejected > 0 THEN (
                    COALESCE((SELECT SUM(c.amount_minor)
                        FROM production_run_cost_lines c
                        WHERE c.run_no = r.run_no), 0)
                    + COALESCE((SELECT SUM(l.value_minor)
                        FROM production_material_issue_lines l
                        JOIN production_material_issues i
                            ON i.doc_no = l.doc_no
                        WHERE i.run_no = r.run_no
                          AND NOT EXISTS (
                              SELECT 1 FROM production_run_cost_lines c2
                              WHERE c2.run_no = r.run_no
                                AND c2.material_issue_doc = i.doc_no
                                AND c2.material_issue_seq = l.seq)), 0)
                ) / (r.bags_produced - r.bags_rejected) ELSE 0 END,
                COALESCE((SELECT c.currency
                    FROM production_run_cost_lines c
                    WHERE c.run_no = r.run_no ORDER BY c.id LIMIT 1), 'GHS'),
                COALESCE((SELECT d.expiry_date
                    FROM production_qa_decisions d
                    WHERE d.run_no = r.run_no AND d.result = 'released'
                    ORDER BY d.id DESC LIMIT 1), r.expiry_date),
                r.shelf_life_days,
                COALESCE((SELECT d.decided_at
                    FROM production_qa_decisions d
                    WHERE d.run_no = r.run_no AND d.result = 'released'
                    ORDER BY d.id DESC LIMIT 1), r.created_at),
                COALESCE((SELECT d.decided_by
                    FROM production_qa_decisions d
                    WHERE d.run_no = r.run_no AND d.result = 'released'
                    ORDER BY d.id DESC LIMIT 1), r.created_by),
                (SELECT l.lot
                    FROM production_material_issue_lines l
                    JOIN production_material_issues i ON i.doc_no = l.doc_no
                    WHERE i.run_no = r.run_no
                      AND lower(l.material) = 'film'
                    ORDER BY i.created_at, l.seq LIMIT 1),
                COALESCE((SELECT d.decided_at
                    FROM production_qa_decisions d
                    WHERE d.run_no = r.run_no AND d.result = 'released'
                    ORDER BY d.id DESC LIMIT 1), r.created_at)
            FROM production_runs r
            WHERE EXISTS (
                SELECT 1 FROM production_qa_decisions d
                WHERE d.run_no = r.run_no AND d.result = 'released')
              AND NOT EXISTS (
                SELECT 1 FROM production_batches b
                WHERE b.batch_code = r.batch_code);
            """),
        new(13, "recall_credits", new[] { "production_recall_credits" }, """
            CREATE TABLE IF NOT EXISTS production_recall_credits (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                recall_no TEXT NOT NULL COLLATE NOCASE,
                stop_id INTEGER NOT NULL,
                trip_no TEXT NOT NULL,
                stop_seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                kind TEXT NOT NULL,
                doc_no TEXT NOT NULL UNIQUE COLLATE NOCASE,
                settled_bags INTEGER NOT NULL,
                gross_minor INTEGER NOT NULL,
                tax_minor INTEGER NOT NULL,
                refund_minor INTEGER NOT NULL,
                loss_at_cost_minor INTEGER,
                currency TEXT NOT NULL,
                business_date TEXT NOT NULL,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_recall_credits_recall
                ON production_recall_credits(recall_no, id);
            CREATE UNIQUE INDEX IF NOT EXISTS idx_recall_credits_stop_kind
                ON production_recall_credits(recall_no, stop_id, kind);
            CREATE TRIGGER IF NOT EXISTS trg_recall_credits_no_update
                BEFORE UPDATE ON production_recall_credits
                BEGIN
                    SELECT RAISE(ABORT, 'recall credits are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_recall_credits_no_delete
                BEFORE DELETE ON production_recall_credits
                BEGIN
                    SELECT RAISE(ABORT, 'recall credits are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_recall_notices_no_update
                BEFORE UPDATE ON production_recall_notices
                BEGIN
                    SELECT RAISE(ABORT, 'recall notices are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_recall_notices_no_delete
                BEFORE DELETE ON production_recall_notices
                BEGIN
                    SELECT RAISE(ABORT, 'recall notices are append-only');
                END;
            """),
        new(14, "material_ledger", new[]
        {
            "payables_suppliers",
            "stock_goods_received",
            "stock_goods_received_lines",
            "stock_movements",
            "payables_supplier_bills",
            "payables_supplier_bill_lines",
        }, """
            CREATE TABLE IF NOT EXISTS payables_suppliers (
                code TEXT PRIMARY KEY COLLATE NOCASE,
                name TEXT NOT NULL,
                type TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS stock_goods_received (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                supplier_code TEXT COLLATE NOCASE,
                supplier_name TEXT,
                delivery_note TEXT NOT NULL,
                bill_ref TEXT COLLATE NOCASE,
                received_by TEXT NOT NULL,
                location TEXT NOT NULL COLLATE NOCASE,
                currency TEXT NOT NULL,
                status TEXT NOT NULL,
                note TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_goods_received_date
                ON stock_goods_received(business_date, doc_no);
            CREATE TABLE IF NOT EXISTS stock_goods_received_lines (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                doc_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                material_code TEXT NOT NULL,
                description TEXT NOT NULL,
                lot TEXT NOT NULL,
                quantity TEXT NOT NULL,
                unit TEXT NOT NULL,
                unit_cost_minor INTEGER NOT NULL,
                value_minor INTEGER NOT NULL,
                currency TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_goods_received_lines_doc
                ON stock_goods_received_lines(doc_no, seq);
            CREATE TABLE IF NOT EXISTS stock_movements (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                item_kind TEXT NOT NULL,
                material TEXT NOT NULL,
                lot TEXT,
                unit TEXT NOT NULL,
                location TEXT NOT NULL COLLATE NOCASE,
                delta_quantity TEXT NOT NULL,
                on_hand_before TEXT NOT NULL,
                on_hand_after TEXT NOT NULL,
                reason_code TEXT NOT NULL,
                ref_type TEXT NOT NULL,
                ref_no TEXT NOT NULL COLLATE NOCASE,
                business_date TEXT NOT NULL,
                occurred_at TEXT NOT NULL,
                unit_cost_minor INTEGER,
                currency TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_stock_movements_date
                ON stock_movements(business_date, occurred_at, id);
            CREATE INDEX IF NOT EXISTS idx_stock_movements_lot
                ON stock_movements(material, lot, location);
            CREATE INDEX IF NOT EXISTS idx_stock_movements_ref
                ON stock_movements(ref_type, ref_no);
            CREATE TRIGGER IF NOT EXISTS trg_stock_movements_no_update
                BEFORE UPDATE ON stock_movements
                BEGIN
                    SELECT RAISE(ABORT, 'stock movements are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_movements_no_delete
                BEFORE DELETE ON stock_movements
                BEGIN
                    SELECT RAISE(ABORT, 'stock movements are append-only');
                END;
            CREATE TABLE IF NOT EXISTS payables_supplier_bills (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                supplier_code TEXT NOT NULL COLLATE NOCASE,
                supplier_name TEXT NOT NULL,
                supplier_invoice_no TEXT,
                goods_received_doc TEXT COLLATE NOCASE,
                description TEXT NOT NULL,
                issued_date TEXT NOT NULL,
                due_date TEXT NOT NULL,
                basis TEXT NOT NULL,
                service_from TEXT,
                service_to TEXT,
                currency TEXT NOT NULL,
                net_minor INTEGER NOT NULL,
                tax_minor INTEGER NOT NULL,
                total_minor INTEGER NOT NULL,
                status TEXT NOT NULL,
                reference TEXT,
                note TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_supplier_bills_supplier
                ON payables_supplier_bills(supplier_code, issued_date, doc_no);
            CREATE TABLE IF NOT EXISTS payables_supplier_bill_lines (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                doc_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                item TEXT NOT NULL,
                cost_kind TEXT NOT NULL,
                lot TEXT,
                quantity TEXT NOT NULL,
                unit TEXT NOT NULL,
                unit_price_minor INTEGER NOT NULL,
                net_minor INTEGER NOT NULL,
                tax_minor INTEGER NOT NULL,
                value_minor INTEGER NOT NULL,
                currency TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_supplier_bill_lines_doc
                ON payables_supplier_bill_lines(doc_no, seq);
            """),
        new(15, "stock_count_transfer", new[]
        {
            "stock_counts",
            "stock_count_lines",
            "stock_transfers",
        }, """
            CREATE TABLE IF NOT EXISTS stock_counts (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                counted_by TEXT NOT NULL,
                location TEXT NOT NULL COLLATE NOCASE,
                scope TEXT NOT NULL,
                note TEXT,
                status TEXT NOT NULL,
                counted_at TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_stock_counts_date
                ON stock_counts(business_date, doc_no);
            CREATE TABLE IF NOT EXISTS stock_count_lines (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                doc_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                item_kind TEXT NOT NULL,
                item TEXT NOT NULL,
                lot TEXT NOT NULL,
                unit TEXT NOT NULL,
                book_quantity TEXT NOT NULL,
                counted_quantity TEXT NOT NULL,
                variance TEXT NOT NULL,
                unit_cost_minor INTEGER NOT NULL,
                value_minor INTEGER NOT NULL,
                currency TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_stock_count_lines_doc
                ON stock_count_lines(doc_no, seq);
            CREATE TABLE IF NOT EXISTS stock_transfers (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                item_kind TEXT NOT NULL,
                item TEXT NOT NULL,
                lot TEXT NOT NULL,
                unit TEXT NOT NULL,
                from_location TEXT NOT NULL COLLATE NOCASE,
                to_location TEXT NOT NULL COLLATE NOCASE,
                quantity TEXT NOT NULL,
                unit_cost_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                reason TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_stock_transfers_date
                ON stock_transfers(business_date, doc_no);
            CREATE TRIGGER IF NOT EXISTS trg_stock_counts_no_update
                BEFORE UPDATE ON stock_counts
                BEGIN
                    SELECT RAISE(ABORT, 'stock counts are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_counts_no_delete
                BEFORE DELETE ON stock_counts
                BEGIN
                    SELECT RAISE(ABORT, 'stock counts are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_count_lines_no_update
                BEFORE UPDATE ON stock_count_lines
                BEGIN
                    SELECT RAISE(ABORT, 'stock count lines are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_count_lines_no_delete
                BEFORE DELETE ON stock_count_lines
                BEGIN
                    SELECT RAISE(ABORT, 'stock count lines are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_transfers_no_update
                BEFORE UPDATE ON stock_transfers
                BEGIN
                    SELECT RAISE(ABORT, 'stock transfers are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_stock_transfers_no_delete
                BEFORE DELETE ON stock_transfers
                BEGIN
                    SELECT RAISE(ABORT, 'stock transfers are append-only');
                END;
            """),
        new(16, "load_out", new[]
        {
            "dispatch_load_outs",
            "dispatch_load_out_stops",
            "dispatch_load_out_batches",
            "dispatch_credit_requests",
        }, """
            CREATE TABLE IF NOT EXISTS dispatch_load_outs (
                trip_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                route_name TEXT NOT NULL,
                route_version INTEGER NOT NULL,
                status TEXT NOT NULL,
                planned_bags INTEGER NOT NULL,
                credit_bags INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                cash_bags INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                blocked_bags INTEGER NOT NULL,
                blocked_minor INTEGER NOT NULL,
                total_value_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                confirmed_at TEXT,
                confirmed_by TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_load_outs_date
                ON dispatch_load_outs(business_date, trip_no);
            CREATE TABLE IF NOT EXISTS dispatch_load_out_stops (
                trip_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                planned_bags INTEGER NOT NULL,
                unit_price_minor INTEGER NOT NULL,
                planned_value_minor INTEGER NOT NULL,
                credit_bags INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                cash_bags INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                credit_limit_minor INTEGER NOT NULL,
                credit_days INTEGER NOT NULL,
                credit_request_bags INTEGER NOT NULL,
                blocked_bags INTEGER NOT NULL,
                blocked_minor INTEGER NOT NULL,
                over_limit_minor INTEGER NOT NULL,
                still_available_minor INTEGER NOT NULL,
                gate_status TEXT NOT NULL,
                pending_request_no TEXT,
                offline INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (trip_no, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_load_out_stops_customer
                ON dispatch_load_out_stops(customer_code, trip_no);
            CREATE TABLE IF NOT EXISTS dispatch_load_out_batches (
                trip_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                batch_code TEXT NOT NULL COLLATE NOCASE,
                expiry_date TEXT NOT NULL,
                bags INTEGER NOT NULL,
                unit_cost_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (trip_no, seq),
                UNIQUE (trip_no, batch_code)
            );
            CREATE TABLE IF NOT EXISTS dispatch_credit_requests (
                request_no TEXT PRIMARY KEY COLLATE NOCASE,
                trip_no TEXT NOT NULL COLLATE NOCASE,
                stop_seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                business_date TEXT NOT NULL,
                limit_minor INTEGER NOT NULL,
                already_on_credit_bags INTEGER NOT NULL,
                already_on_credit_minor INTEGER NOT NULL,
                requested_bags INTEGER NOT NULL,
                requested_minor INTEGER NOT NULL,
                limit_used_after_minor INTEGER NOT NULL,
                over_limit_minor INTEGER NOT NULL,
                status TEXT NOT NULL,
                source TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_credit_requests_trip
                ON dispatch_credit_requests(trip_no, stop_seq);
            CREATE INDEX IF NOT EXISTS idx_credit_requests_status
                ON dispatch_credit_requests(status, business_date, request_no);
            CREATE TRIGGER IF NOT EXISTS trg_load_out_batches_no_update
                BEFORE UPDATE ON dispatch_load_out_batches
                BEGIN
                    SELECT RAISE(ABORT, 'load-out batch allocations are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_load_out_batches_no_delete
                BEFORE DELETE ON dispatch_load_out_batches
                BEGIN
                    SELECT RAISE(ABORT, 'load-out batch allocations are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_credit_requests_no_update
                BEFORE UPDATE ON dispatch_credit_requests
                BEGIN
                    SELECT RAISE(ABORT, 'credit requests are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_credit_requests_no_delete
                BEFORE DELETE ON dispatch_credit_requests
                BEGIN
                    SELECT RAISE(ABORT, 'credit requests are append-only');
                END;
            """),
        new(17, "trip_settlement", new[]
        {
            "trip_settlements",
            "trip_settlement_stops",
            "trip_settlement_batches",
        }, """
            CREATE TABLE IF NOT EXISTS trip_settlements (
                trip_no TEXT PRIMARY KEY COLLATE NOCASE,
                business_date TEXT NOT NULL,
                route_name TEXT NOT NULL,
                route_version INTEGER NOT NULL,
                rider_code TEXT NOT NULL,
                rider_name TEXT NOT NULL,
                vehicle_plate TEXT NOT NULL,
                vehicle_type TEXT NOT NULL,
                status TEXT NOT NULL,
                loaded_bags INTEGER NOT NULL,
                sold_bags INTEGER NOT NULL,
                returned_bags INTEGER NOT NULL,
                credit_bags INTEGER NOT NULL,
                damaged_bags INTEGER NOT NULL DEFAULT 0,
                value_loaded_minor INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                momo_minor INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                unsold_minor INTEGER NOT NULL,
                discounts_minor INTEGER NOT NULL DEFAULT 0,
                price_overrides_minor INTEGER NOT NULL DEFAULT 0,
                tax_minor INTEGER NOT NULL DEFAULT 0,
                tax_code TEXT NOT NULL DEFAULT '',
                accounted_minor INTEGER NOT NULL,
                variance_minor INTEGER NOT NULL,
                variance_reason TEXT,
                variance_note TEXT,
                settled_at TEXT NOT NULL,
                settled_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS trip_settlement_stops (
                trip_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL,
                customer_name TEXT NOT NULL,
                planned_bags INTEGER NOT NULL,
                outcome TEXT NOT NULL,
                delivered_bags INTEGER NOT NULL,
                returned_bags INTEGER NOT NULL,
                return_reason TEXT,
                skip_reason TEXT,
                credit_bags INTEGER NOT NULL,
                unit_price_minor INTEGER NOT NULL,
                sale_value_minor INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL,
                momo_minor INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                unsold_minor INTEGER NOT NULL,
                shortfall_minor INTEGER NOT NULL,
                PRIMARY KEY (trip_no, seq)
            );
            CREATE TABLE IF NOT EXISTS trip_settlement_batches (
                trip_no TEXT NOT NULL COLLATE NOCASE,
                stop_seq INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                batch_code TEXT NOT NULL,
                delivered_bags INTEGER NOT NULL,
                returned_bags INTEGER NOT NULL,
                PRIMARY KEY (trip_no, stop_seq, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_trip_settlements_date
                ON trip_settlements(business_date);
            CREATE INDEX IF NOT EXISTS idx_trip_settlement_stops_trip
                ON trip_settlement_stops(trip_no);
            CREATE INDEX IF NOT EXISTS idx_trip_settlement_batches_trip
                ON trip_settlement_batches(trip_no, stop_seq);
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlements_no_update
                BEFORE UPDATE ON trip_settlements
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlements are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlements_no_delete
                BEFORE DELETE ON trip_settlements
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlements are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlement_stops_no_update
                BEFORE UPDATE ON trip_settlement_stops
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlement stops are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlement_stops_no_delete
                BEFORE DELETE ON trip_settlement_stops
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlement stops are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlement_batches_no_update
                BEFORE UPDATE ON trip_settlement_batches
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlement batches are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_trip_settlement_batches_no_delete
                BEFORE DELETE ON trip_settlement_batches
                BEGIN
                    SELECT RAISE(ABORT, 'trip settlement batches are append-only');
                END;
            """),
        new(18, "approvals", new[]
        {
            "approval_decisions",
        }, """
            CREATE TABLE IF NOT EXISTS approval_decisions (
                decision_no TEXT PRIMARY KEY,
                kind TEXT NOT NULL,
                subject TEXT NOT NULL COLLATE NOCASE,
                outcome TEXT NOT NULL,
                reason TEXT NOT NULL DEFAULT '',
                note TEXT,
                amount_minor INTEGER NOT NULL DEFAULT 0,
                decided_by TEXT NOT NULL,
                decided_at TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS idx_approval_decisions_subject
                ON approval_decisions(kind, subject COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS idx_approval_decisions_kind
                ON approval_decisions(kind);
            CREATE TRIGGER IF NOT EXISTS trg_approval_decisions_no_update
                BEFORE UPDATE ON approval_decisions
                BEGIN
                    SELECT RAISE(ABORT, 'approval decisions are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_approval_decisions_no_delete
                BEFORE DELETE ON approval_decisions
                BEGIN
                    SELECT RAISE(ABORT, 'approval decisions are append-only');
                END;
            """),
        new(19, "sale_documents", new[]
        {
            "sale_documents",
            "sale_document_lines",
            "sale_document_batches",
            "credit_notes",
            "customer_payments",
            "payment_allocations",
        }, """
            CREATE TABLE IF NOT EXISTS sale_documents (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                doc_type TEXT NOT NULL,
                status TEXT NOT NULL DEFAULT 'posted',
                business_date TEXT NOT NULL,
                due_date TEXT,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                trip_no TEXT NOT NULL COLLATE NOCASE,
                stop_seq INTEGER NOT NULL,
                rider_name TEXT NOT NULL DEFAULT '',
                vehicle_plate TEXT NOT NULL DEFAULT '',
                currency TEXT NOT NULL,
                product_sku TEXT NOT NULL,
                product_name TEXT NOT NULL,
                subtotal_minor INTEGER NOT NULL,
                discount_minor INTEGER NOT NULL DEFAULT 0,
                tax_minor INTEGER NOT NULL DEFAULT 0,
                tax_code TEXT NOT NULL DEFAULT '',
                total_minor INTEGER NOT NULL,
                cash_minor INTEGER NOT NULL DEFAULT 0,
                momo_minor INTEGER NOT NULL DEFAULT 0,
                credit_minor INTEGER NOT NULL DEFAULT 0,
                variance_minor INTEGER NOT NULL DEFAULT 0,
                credit_limit_minor INTEGER,
                limit_after_minor INTEGER,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                UNIQUE (trip_no, stop_seq, doc_type)
            );
            CREATE INDEX IF NOT EXISTS idx_sale_documents_date
                ON sale_documents(business_date, doc_type);
            CREATE INDEX IF NOT EXISTS idx_sale_documents_customer
                ON sale_documents(customer_code, business_date);
            CREATE INDEX IF NOT EXISTS idx_sale_documents_trip
                ON sale_documents(trip_no, stop_seq);
            CREATE TABLE IF NOT EXISTS sale_document_lines (
                doc_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                product_sku TEXT NOT NULL,
                product_name TEXT NOT NULL,
                quantity INTEGER NOT NULL,
                unit_price_minor INTEGER NOT NULL,
                discount_minor INTEGER NOT NULL DEFAULT 0,
                tax_minor INTEGER NOT NULL DEFAULT 0,
                line_total_minor INTEGER NOT NULL,
                PRIMARY KEY (doc_no, seq)
            );
            CREATE TABLE IF NOT EXISTS sale_document_batches (
                doc_no TEXT NOT NULL COLLATE NOCASE,
                line_seq INTEGER NOT NULL,
                seq INTEGER NOT NULL,
                batch_code TEXT NOT NULL COLLATE NOCASE,
                quantity INTEGER NOT NULL,
                unit_cost_minor INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (doc_no, line_seq, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_sale_document_batches_batch
                ON sale_document_batches(batch_code, doc_no);
            CREATE TABLE IF NOT EXISTS credit_notes (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                invoice_doc_no TEXT NOT NULL COLLATE NOCASE,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                business_date TEXT NOT NULL,
                bags INTEGER NOT NULL,
                unit_price_minor INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                discount_minor INTEGER NOT NULL DEFAULT 0,
                tax_minor INTEGER NOT NULL DEFAULT 0,
                total_minor INTEGER NOT NULL,
                reason TEXT NOT NULL DEFAULT '',
                note TEXT,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_credit_notes_invoice
                ON credit_notes(invoice_doc_no, doc_no);
            CREATE INDEX IF NOT EXISTS idx_credit_notes_customer
                ON credit_notes(customer_code, business_date);
            CREATE TABLE IF NOT EXISTS customer_payments (
                payment_no TEXT PRIMARY KEY COLLATE NOCASE,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                method TEXT NOT NULL,
                account_code TEXT NOT NULL,
                account_name TEXT NOT NULL,
                account_msisdn TEXT,
                reference TEXT,
                amount_minor INTEGER NOT NULL,
                applied_minor INTEGER NOT NULL DEFAULT 0,
                unapplied_minor INTEGER NOT NULL DEFAULT 0,
                currency TEXT NOT NULL,
                business_date TEXT NOT NULL,
                received_at TEXT NOT NULL,
                received_by TEXT NOT NULL,
                note TEXT,
                invoice_open_minor INTEGER NOT NULL DEFAULT 0,
                credited_minor INTEGER NOT NULL DEFAULT 0,
                owes_before_minor INTEGER NOT NULL DEFAULT 0,
                oldest_due_date TEXT,
                open_invoice_count INTEGER NOT NULL DEFAULT 0,
                open_invoice_doc_nos TEXT NOT NULL DEFAULT '',
                debtors_before_count INTEGER NOT NULL DEFAULT 0,
                debtors_before_minor INTEGER NOT NULL DEFAULT 0,
                debtors_after_count INTEGER NOT NULL DEFAULT 0,
                debtors_after_minor INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_customer_payments_customer
                ON customer_payments(customer_code, business_date);
            CREATE TABLE IF NOT EXISTS payment_allocations (
                payment_no TEXT NOT NULL COLLATE NOCASE,
                seq INTEGER NOT NULL,
                invoice_doc_no TEXT NOT NULL COLLATE NOCASE,
                amount_minor INTEGER NOT NULL,
                PRIMARY KEY (payment_no, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_payment_allocations_invoice
                ON payment_allocations(invoice_doc_no, payment_no);
            CREATE TRIGGER IF NOT EXISTS trg_sale_documents_no_update
                BEFORE UPDATE ON sale_documents
                BEGIN
                    SELECT RAISE(ABORT, 'sale documents are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_sale_documents_no_delete
                BEFORE DELETE ON sale_documents
                BEGIN
                    SELECT RAISE(ABORT, 'sale documents are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_sale_document_lines_no_update
                BEFORE UPDATE ON sale_document_lines
                BEGIN
                    SELECT RAISE(ABORT, 'sale document lines are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_sale_document_lines_no_delete
                BEFORE DELETE ON sale_document_lines
                BEGIN
                    SELECT RAISE(ABORT, 'sale document lines are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_sale_document_batches_no_update
                BEFORE UPDATE ON sale_document_batches
                BEGIN
                    SELECT RAISE(ABORT, 'sale document batches are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_sale_document_batches_no_delete
                BEFORE DELETE ON sale_document_batches
                BEGIN
                    SELECT RAISE(ABORT, 'sale document batches are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_credit_notes_no_update
                BEFORE UPDATE ON credit_notes
                BEGIN
                    SELECT RAISE(ABORT, 'credit notes are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_credit_notes_no_delete
                BEFORE DELETE ON credit_notes
                BEGIN
                    SELECT RAISE(ABORT, 'credit notes are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_customer_payments_no_update
                BEFORE UPDATE ON customer_payments
                BEGIN
                    SELECT RAISE(ABORT, 'customer payments are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_customer_payments_no_delete
                BEFORE DELETE ON customer_payments
                BEGIN
                    SELECT RAISE(ABORT, 'customer payments are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_payment_allocations_no_update
                BEFORE UPDATE ON payment_allocations
                BEGIN
                    SELECT RAISE(ABORT, 'payment allocations are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_payment_allocations_no_delete
                BEFORE DELETE ON payment_allocations
                BEGIN
                    SELECT RAISE(ABORT, 'payment allocations are append-only');
                END;
            """),
        new(20, "cash_book", new[]
        {
            "money_movements",
            "money_transfers",
            "money_reconciliations",
            "money_reconciliation_locks",
            "money_reconciliation_acceptances",
        }, """
            CREATE TABLE IF NOT EXISTS money_movements (
                movement_no TEXT NOT NULL COLLATE NOCASE,
                leg INTEGER NOT NULL DEFAULT 0,
                account_code TEXT NOT NULL COLLATE NOCASE,
                account_name TEXT NOT NULL,
                account_kind TEXT NOT NULL,
                business_date TEXT NOT NULL,
                kind TEXT NOT NULL,
                direction TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                delta_minor INTEGER NOT NULL,
                balance_before_minor INTEGER NOT NULL,
                balance_after_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                reference TEXT,
                reason TEXT,
                note TEXT,
                counterparty TEXT,
                label TEXT NOT NULL,
                transfer_no TEXT,
                source_type TEXT NOT NULL,
                source_ref TEXT NOT NULL,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (movement_no, leg)
            );
            CREATE INDEX IF NOT EXISTS idx_money_movements_account_date
                ON money_movements(account_code, business_date);
            CREATE INDEX IF NOT EXISTS idx_money_movements_date
                ON money_movements(business_date, posted_at);
            CREATE INDEX IF NOT EXISTS idx_money_movements_transfer
                ON money_movements(transfer_no, leg);
            CREATE UNIQUE INDEX IF NOT EXISTS idx_money_movements_source
                ON money_movements(source_type, source_ref, account_code);
            CREATE TABLE IF NOT EXISTS money_transfers (
                transfer_no TEXT PRIMARY KEY COLLATE NOCASE,
                from_account_code TEXT NOT NULL COLLATE NOCASE,
                from_account_name TEXT NOT NULL,
                from_account_label TEXT NOT NULL,
                to_account_code TEXT NOT NULL COLLATE NOCASE,
                to_account_name TEXT NOT NULL,
                to_account_label TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                business_date TEXT NOT NULL,
                reason TEXT NOT NULL,
                note TEXT,
                currency TEXT NOT NULL,
                from_before_minor INTEGER NOT NULL,
                from_after_minor INTEGER NOT NULL,
                to_before_minor INTEGER NOT NULL,
                to_after_minor INTEGER NOT NULL,
                total_before_minor INTEGER NOT NULL,
                total_after_minor INTEGER NOT NULL,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_money_transfers_date
                ON money_transfers(business_date, posted_at);
            CREATE TABLE IF NOT EXISTS money_reconciliations (
                reconciliation_no TEXT PRIMARY KEY COLLATE NOCASE,
                account_code TEXT NOT NULL COLLATE NOCASE,
                account_name TEXT NOT NULL,
                account_kind TEXT NOT NULL,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                opening_minor INTEGER NOT NULL,
                in_minor INTEGER NOT NULL,
                out_minor INTEGER NOT NULL,
                closing_minor INTEGER NOT NULL,
                line_count INTEGER NOT NULL,
                counted_minor INTEGER,
                statement_closing_minor INTEGER,
                device_closing_minor INTEGER,
                observed_minor INTEGER,
                difference_minor INTEGER,
                statement_ref TEXT,
                note TEXT,
                counted_by TEXT,
                counted_at TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                UNIQUE (account_code, period_start, period_end)
            );
            CREATE INDEX IF NOT EXISTS idx_money_reconciliations_account
                ON money_reconciliations(account_code, period_start, period_end);
            CREATE TABLE IF NOT EXISTS money_reconciliation_locks (
                reconciliation_no TEXT PRIMARY KEY COLLATE NOCASE,
                locked_by TEXT NOT NULL,
                locked_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS money_reconciliation_acceptances (
                reconciliation_no TEXT PRIMARY KEY COLLATE NOCASE,
                reason TEXT NOT NULL,
                accepted_by TEXT NOT NULL,
                accepted_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TRIGGER IF NOT EXISTS trg_money_movements_no_update
                BEFORE UPDATE ON money_movements
                BEGIN
                    SELECT RAISE(ABORT, 'money movements are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_money_movements_no_delete
                BEFORE DELETE ON money_movements
                BEGIN
                    SELECT RAISE(ABORT, 'money movements are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_money_transfers_no_update
                BEFORE UPDATE ON money_transfers
                BEGIN
                    SELECT RAISE(ABORT, 'money transfers are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_money_transfers_no_delete
                BEFORE DELETE ON money_transfers
                BEGIN
                    SELECT RAISE(ABORT, 'money transfers are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_recon_no_update
                BEFORE UPDATE ON money_reconciliations
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliations are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_recon_no_delete
                BEFORE DELETE ON money_reconciliations
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliations are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_lock_no_update
                BEFORE UPDATE ON money_reconciliation_locks
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliation locks are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_lock_no_delete
                BEFORE DELETE ON money_reconciliation_locks
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliation locks are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_accept_no_update
                BEFORE UPDATE ON money_reconciliation_acceptances
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliation acceptances are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_cash_accept_no_delete
                BEFORE DELETE ON money_reconciliation_acceptances
                BEGIN
                    SELECT RAISE(ABORT, 'reconciliation acceptances are append-only');
                END;
            """),
        new(21, "receivables", new[]
        {
            "receivable_write_offs",
        }, """
            CREATE TABLE IF NOT EXISTS receivable_write_offs (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                invoice_doc_no TEXT NOT NULL COLLATE NOCASE,
                customer_code TEXT NOT NULL COLLATE NOCASE,
                customer_name TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                business_date TEXT NOT NULL,
                reason TEXT NOT NULL,
                note TEXT,
                outstanding_before_minor INTEGER NOT NULL,
                outstanding_after_minor INTEGER NOT NULL,
                debtors_before_minor INTEGER NOT NULL,
                debtors_after_minor INTEGER NOT NULL,
                written_off_by TEXT NOT NULL,
                written_off_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_write_offs_invoice
                ON receivable_write_offs(invoice_doc_no, doc_no);
            CREATE INDEX IF NOT EXISTS idx_write_offs_customer
                ON receivable_write_offs(customer_code, business_date);
            CREATE TRIGGER IF NOT EXISTS trg_write_offs_no_update
                BEFORE UPDATE ON receivable_write_offs
                BEGIN
                    SELECT RAISE(ABORT, 'write-offs are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_write_offs_no_delete
                BEFORE DELETE ON receivable_write_offs
                BEGIN
                    SELECT RAISE(ABORT, 'write-offs are append-only');
                END;
            ALTER TABLE customer_payments
                ADD COLUMN writeoff_minor INTEGER NOT NULL DEFAULT 0;
            """),
        new(22, "payables_utilities", new[]
        {
            "payables_payouts",
            "utility_schedules",
            "utility_accruals",
            "utility_accrual_reversals",
            "utility_difference_docs",
        }, """
            CREATE TABLE IF NOT EXISTS payables_payouts (
                voucher_no TEXT PRIMARY KEY COLLATE NOCASE,
                bill_doc_no TEXT NOT NULL COLLATE NOCASE,
                supplier_code TEXT NOT NULL COLLATE NOCASE,
                supplier_name TEXT NOT NULL,
                bill_description TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                discount_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                account_code TEXT NOT NULL COLLATE NOCASE,
                account_name TEXT NOT NULL,
                account_kind TEXT NOT NULL,
                business_date TEXT NOT NULL,
                reference TEXT,
                note TEXT,
                bill_open_before_minor INTEGER NOT NULL,
                bill_open_after_minor INTEGER NOT NULL,
                payables_before_minor INTEGER NOT NULL,
                payables_after_minor INTEGER NOT NULL,
                cash_before_minor INTEGER NOT NULL,
                cash_after_minor INTEGER NOT NULL,
                posted_at TEXT NOT NULL,
                posted_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_payouts_bill
                ON payables_payouts(bill_doc_no, voucher_no);
            CREATE INDEX IF NOT EXISTS idx_payouts_date
                ON payables_payouts(business_date, voucher_no);
            CREATE TRIGGER IF NOT EXISTS trg_payouts_no_update
                BEFORE UPDATE ON payables_payouts
                BEGIN
                    SELECT RAISE(ABORT, 'payouts are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_payouts_no_delete
                BEFORE DELETE ON payables_payouts
                BEGIN
                    SELECT RAISE(ABORT, 'payouts are append-only');
                END;
            CREATE TABLE IF NOT EXISTS utility_schedules (
                schedule_no TEXT PRIMARY KEY COLLATE NOCASE,
                supplier_code TEXT NOT NULL COLLATE NOCASE,
                supplier_name TEXT NOT NULL,
                account_ref TEXT NOT NULL,
                cost_kind TEXT NOT NULL,
                next_due TEXT NOT NULL,
                frequency TEXT NOT NULL,
                state TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TRIGGER IF NOT EXISTS trg_utility_sched_no_update
                BEFORE UPDATE ON utility_schedules
                BEGIN
                    SELECT RAISE(ABORT, 'utility schedules are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_utility_sched_no_delete
                BEFORE DELETE ON utility_schedules
                BEGIN
                    SELECT RAISE(ABORT, 'utility schedules are append-only');
                END;
            CREATE TABLE IF NOT EXISTS utility_accruals (
                accrual_no TEXT PRIMARY KEY COLLATE NOCASE,
                supplier_code TEXT NOT NULL COLLATE NOCASE,
                supplier_name TEXT NOT NULL,
                account_ref TEXT,
                cost_kind TEXT NOT NULL,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                basis TEXT NOT NULL,
                source_bill_doc TEXT,
                source_quantity TEXT,
                source_unit TEXT,
                source_amount_minor INTEGER NOT NULL,
                amount_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                raised_by TEXT NOT NULL,
                raised_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_utility_accruals_period
                ON utility_accruals(period_start, period_end, supplier_code, cost_kind);
            CREATE TRIGGER IF NOT EXISTS trg_utility_accrual_no_update
                BEFORE UPDATE ON utility_accruals
                BEGIN
                    SELECT RAISE(ABORT, 'utility accruals are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_utility_accrual_no_delete
                BEFORE DELETE ON utility_accruals
                BEGIN
                    SELECT RAISE(ABORT, 'utility accruals are append-only');
                END;
            CREATE TABLE IF NOT EXISTS utility_accrual_reversals (
                accrual_no TEXT PRIMARY KEY COLLATE NOCASE,
                bill_doc_no TEXT NOT NULL COLLATE NOCASE,
                accrual_amount_minor INTEGER NOT NULL,
                bill_amount_minor INTEGER NOT NULL,
                difference_minor INTEGER NOT NULL,
                difference_doc_no TEXT,
                reversed_by TEXT NOT NULL,
                reversed_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TRIGGER IF NOT EXISTS trg_utility_rev_no_update
                BEFORE UPDATE ON utility_accrual_reversals
                BEGIN
                    SELECT RAISE(ABORT, 'utility reversals are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_utility_rev_no_delete
                BEFORE DELETE ON utility_accrual_reversals
                BEGIN
                    SELECT RAISE(ABORT, 'utility reversals are append-only');
                END;
            CREATE TABLE IF NOT EXISTS utility_difference_docs (
                doc_no TEXT PRIMARY KEY COLLATE NOCASE,
                accrual_no TEXT NOT NULL COLLATE NOCASE,
                bill_doc_no TEXT NOT NULL COLLATE NOCASE,
                supplier_code TEXT NOT NULL COLLATE NOCASE,
                cost_kind TEXT NOT NULL,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                amount_minor INTEGER NOT NULL,
                currency TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TRIGGER IF NOT EXISTS trg_utility_diff_no_update
                BEFORE UPDATE ON utility_difference_docs
                BEGIN
                    SELECT RAISE(ABORT, 'utility differences are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_utility_diff_no_delete
                BEFORE DELETE ON utility_difference_docs
                BEGIN
                    SELECT RAISE(ABORT, 'utility differences are append-only');
                END;
            """),
        new(23, "tax_return", new[]
        {
            "tax_filings",
        }, """
            CREATE TABLE IF NOT EXISTS tax_filings (
                filing_no TEXT PRIMARY KEY COLLATE NOCASE,
                period_key TEXT NOT NULL UNIQUE COLLATE NOCASE,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                basis TEXT NOT NULL,
                currency TEXT NOT NULL,
                value_minor INTEGER NOT NULL,
                taxable_base_minor INTEGER NOT NULL,
                output_tax_minor INTEGER NOT NULL,
                input_tax_minor INTEGER NOT NULL,
                claimable_input_minor INTEGER NOT NULL,
                not_claimable_input_minor INTEGER NOT NULL,
                withholding_minor INTEGER NOT NULL DEFAULT 0,
                net_payable_minor INTEGER NOT NULL,
                line_count INTEGER NOT NULL,
                note TEXT,
                filed_by TEXT NOT NULL,
                filed_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_tax_filings_period
                ON tax_filings(period_start, period_end, filing_no);
            CREATE TRIGGER IF NOT EXISTS trg_tax_filings_no_update
                BEFORE UPDATE ON tax_filings
                BEGIN
                    SELECT RAISE(ABORT, 'tax filings are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_tax_filings_no_delete
                BEFORE DELETE ON tax_filings
                BEGIN
                    SELECT RAISE(ABORT, 'tax filings are append-only');
                END;
            """),
        new(24, "close_audit", new[]
        {
            "day_closes",
            "day_close_attempts",
            "day_close_reopens",
            "period_snapshots",
            "period_reopens",
            "report_signatures",
            "audit_trail",
        }, """
            CREATE TABLE IF NOT EXISTS day_closes (
                business_date TEXT PRIMARY KEY,
                status TEXT NOT NULL,
                attempt INTEGER NOT NULL,
                as_of TEXT NOT NULL,
                closed_by TEXT,
                closed_at TEXT,
                shop_name TEXT,
                reopened_by TEXT,
                reopened_at TEXT,
                reopen_reason TEXT,
                snapshot_json TEXT NOT NULL DEFAULT '{}',
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_day_closes_status
                ON day_closes(status, business_date);
            CREATE TABLE IF NOT EXISTS day_close_attempts (
                business_date TEXT NOT NULL,
                attempt INTEGER NOT NULL,
                closed_by TEXT NOT NULL,
                closed_at TEXT NOT NULL,
                bags_left INTEGER NOT NULL,
                bags_right INTEGER NOT NULL,
                bags_difference INTEGER NOT NULL,
                money_left INTEGER NOT NULL,
                money_right INTEGER NOT NULL,
                money_difference INTEGER NOT NULL,
                snapshot_json TEXT NOT NULL,
                created_at TEXT NOT NULL,
                PRIMARY KEY (business_date, attempt)
            );
            CREATE TABLE IF NOT EXISTS day_close_reopens (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                business_date TEXT NOT NULL,
                reason TEXT NOT NULL,
                reopened_by TEXT NOT NULL,
                reopened_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_day_close_reopens_date
                ON day_close_reopens(business_date, id);
            CREATE TABLE IF NOT EXISTS period_snapshots (
                period_key TEXT PRIMARY KEY,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                status TEXT NOT NULL,
                revision INTEGER NOT NULL,
                mapping_version TEXT NOT NULL,
                currency TEXT NOT NULL,
                debit_minor INTEGER NOT NULL,
                credit_minor INTEGER NOT NULL,
                difference_minor INTEGER NOT NULL,
                receivables_minor INTEGER NOT NULL,
                documents_json TEXT NOT NULL,
                blockers_json TEXT NOT NULL DEFAULT '[]',
                closed_by TEXT NOT NULL,
                closed_at TEXT NOT NULL,
                reopened_by TEXT,
                reopened_at TEXT,
                reopen_reason TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_period_snapshots_start
                ON period_snapshots(period_start, period_end);
            CREATE TABLE IF NOT EXISTS period_reopens (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                period_key TEXT NOT NULL,
                reason TEXT NOT NULL,
                reopened_by TEXT NOT NULL,
                reopened_at TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_period_reopens_key
                ON period_reopens(period_key, id);
            CREATE TABLE IF NOT EXISTS report_signatures (
                signature_no TEXT PRIMARY KEY COLLATE NOCASE,
                report_kind TEXT NOT NULL,
                period_start TEXT NOT NULL,
                period_end TEXT NOT NULL,
                revision INTEGER NOT NULL,
                role TEXT NOT NULL,
                actor TEXT NOT NULL,
                signed_at TEXT NOT NULL,
                created_at TEXT NOT NULL,
                UNIQUE (report_kind, period_start, revision, role)
            );
            CREATE INDEX IF NOT EXISTS idx_report_signatures_period
                ON report_signatures(report_kind, period_start, revision);
            CREATE TABLE IF NOT EXISTS audit_trail (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                recorded_at TEXT NOT NULL,
                actor TEXT NOT NULL,
                object TEXT NOT NULL,
                action TEXT NOT NULL,
                reason TEXT NOT NULL DEFAULT '',
                document TEXT NOT NULL DEFAULT '',
                kind TEXT NOT NULL DEFAULT '',
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_audit_trail_recorded
                ON audit_trail(recorded_at, id);
            CREATE INDEX IF NOT EXISTS idx_audit_trail_document
                ON audit_trail(document, id);
            CREATE TRIGGER IF NOT EXISTS trg_day_close_attempts_no_update
                BEFORE UPDATE ON day_close_attempts
                BEGIN
                    SELECT RAISE(ABORT, 'day close attempts are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_day_close_attempts_no_delete
                BEFORE DELETE ON day_close_attempts
                BEGIN
                    SELECT RAISE(ABORT, 'day close attempts are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_day_close_reopens_no_update
                BEFORE UPDATE ON day_close_reopens
                BEGIN
                    SELECT RAISE(ABORT, 'day close reopens are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_day_close_reopens_no_delete
                BEFORE DELETE ON day_close_reopens
                BEGIN
                    SELECT RAISE(ABORT, 'day close reopens are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_period_reopens_no_update
                BEFORE UPDATE ON period_reopens
                BEGIN
                    SELECT RAISE(ABORT, 'period reopens are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_period_reopens_no_delete
                BEFORE DELETE ON period_reopens
                BEGIN
                    SELECT RAISE(ABORT, 'period reopens are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_report_signatures_no_update
                BEFORE UPDATE ON report_signatures
                BEGIN
                    SELECT RAISE(ABORT, 'report signatures are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_report_signatures_no_delete
                BEFORE DELETE ON report_signatures
                BEGIN
                    SELECT RAISE(ABORT, 'report signatures are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_audit_trail_no_update
                BEFORE UPDATE ON audit_trail
                BEGIN
                    SELECT RAISE(ABORT, 'audit trail is append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_audit_trail_no_delete
                BEFORE DELETE ON audit_trail
                BEGIN
                    SELECT RAISE(ABORT, 'audit trail is append-only');
                END;
            """),
        new(25, "rider_handset", new[]
        {
            "dispatch_rider_stop_events",
        }, """
            CREATE TABLE IF NOT EXISTS dispatch_rider_stop_events (
                client_event_id TEXT PRIMARY KEY,
                device_id TEXT NOT NULL DEFAULT '',
                trip_no TEXT NOT NULL COLLATE NOCASE,
                stop_seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL,
                customer_name TEXT NOT NULL,
                kind TEXT NOT NULL,
                payment_mode TEXT NOT NULL DEFAULT '',
                bags INTEGER NOT NULL DEFAULT 0,
                amount_minor INTEGER NOT NULL DEFAULT 0,
                reason TEXT,
                note TEXT,
                status TEXT NOT NULL,
                request_no TEXT,
                local_seq INTEGER NOT NULL DEFAULT 0,
                occurred_at TEXT,
                received_at TEXT NOT NULL,
                received_by TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_rider_stop_events_trip
                ON dispatch_rider_stop_events(trip_no, stop_seq);
            CREATE INDEX IF NOT EXISTS idx_rider_stop_events_status
                ON dispatch_rider_stop_events(status);
            CREATE TRIGGER IF NOT EXISTS trg_rider_stop_events_no_update
                BEFORE UPDATE ON dispatch_rider_stop_events
                BEGIN
                    SELECT RAISE(ABORT, 'rider stop events are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_rider_stop_events_no_delete
                BEFORE DELETE ON dispatch_rider_stop_events
                BEGIN
                    SELECT RAISE(ABORT, 'rider stop events are append-only');
                END;
            """),
        new(26, "rider_sync", new[]
        {
            "dispatch_rider_devices",
            "dispatch_rider_stop_suggestions",
        }, """
            CREATE TABLE IF NOT EXISTS dispatch_rider_devices (
                device_id TEXT PRIMARY KEY,
                rider_code TEXT NOT NULL COLLATE NOCASE,
                rider_name TEXT NOT NULL,
                label TEXT NOT NULL DEFAULT '',
                platform TEXT NOT NULL DEFAULT '',
                app_version TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL DEFAULT 'active',
                registered_at TEXT NOT NULL,
                last_seen_at TEXT NOT NULL,
                revoked_at TEXT,
                revoked_by TEXT,
                wipe_requested INTEGER NOT NULL DEFAULT 0,
                wipe_requested_at TEXT,
                wipe_requested_by TEXT,
                wiped_at TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_rider_devices_rider
                ON dispatch_rider_devices(rider_code);
            CREATE INDEX IF NOT EXISTS idx_rider_devices_status
                ON dispatch_rider_devices(status);
            CREATE TABLE IF NOT EXISTS dispatch_rider_stop_suggestions (
                client_event_id TEXT PRIMARY KEY,
                device_id TEXT NOT NULL DEFAULT '',
                trip_no TEXT NOT NULL COLLATE NOCASE,
                stop_seq INTEGER NOT NULL,
                customer_code TEXT NOT NULL,
                customer_name TEXT NOT NULL,
                kind TEXT NOT NULL,
                payment_mode TEXT NOT NULL DEFAULT '',
                bags INTEGER NOT NULL DEFAULT 0,
                amount_minor INTEGER NOT NULL DEFAULT 0,
                reason TEXT,
                note TEXT,
                local_seq INTEGER NOT NULL DEFAULT 0,
                occurred_at TEXT,
                winner_client_event_id TEXT NOT NULL,
                winner_device_id TEXT NOT NULL DEFAULT '',
                winner_status TEXT NOT NULL,
                winner_bags INTEGER NOT NULL DEFAULT 0,
                winner_payment_mode TEXT NOT NULL DEFAULT '',
                winner_amount_minor INTEGER NOT NULL DEFAULT 0,
                winner_recorded_label TEXT NOT NULL,
                status TEXT NOT NULL DEFAULT 'kept_as_suggestion',
                received_at TEXT NOT NULL,
                received_by TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_rider_stop_suggestions_trip
                ON dispatch_rider_stop_suggestions(trip_no, stop_seq);
            CREATE INDEX IF NOT EXISTS idx_rider_stop_suggestions_status
                ON dispatch_rider_stop_suggestions(status);
            CREATE TRIGGER IF NOT EXISTS trg_rider_stop_suggestions_no_update
                BEFORE UPDATE ON dispatch_rider_stop_suggestions
                BEGIN
                    SELECT RAISE(ABORT, 'rider stop suggestions are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_rider_stop_suggestions_no_delete
                BEFORE DELETE ON dispatch_rider_stop_suggestions
                BEGIN
                    SELECT RAISE(ABORT, 'rider stop suggestions are append-only');
                END;
            """),
        new(27, "ops_alerts", new[] { "ops_alerts" }, """
            CREATE TABLE IF NOT EXISTS ops_alerts (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                alert_key TEXT NOT NULL UNIQUE,
                kind TEXT NOT NULL,
                subject TEXT NOT NULL,
                basis TEXT NOT NULL DEFAULT '',
                due_on TEXT,
                state TEXT NOT NULL DEFAULT 'open',
                raised_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                resolved_at TEXT,
                resolved_by TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_ops_alerts_kind_state
                ON ops_alerts(kind, state);
            CREATE INDEX IF NOT EXISTS idx_ops_alerts_state_due
                ON ops_alerts(state, due_on, alert_key);
            """),
        new(28, "production_telemetry",
            new[] { "production_telemetry_events", "production_telemetry_rejections" }, """
            CREATE TABLE IF NOT EXISTS production_telemetry_events (
                event_id TEXT PRIMARY KEY COLLATE NOCASE,
                machine TEXT NOT NULL COLLATE NOCASE,
                channel TEXT NOT NULL,
                sequence INTEGER NOT NULL,
                reading REAL NOT NULL,
                unit TEXT NOT NULL,
                run_no TEXT NOT NULL COLLATE NOCASE,
                occurred_at TEXT NOT NULL,
                received_at TEXT NOT NULL,
                received_by TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_telemetry_stream_sequence
                ON production_telemetry_events(machine, channel, sequence);
            CREATE INDEX IF NOT EXISTS idx_telemetry_run_channel
                ON production_telemetry_events(run_no, channel);
            CREATE TRIGGER IF NOT EXISTS trg_telemetry_events_no_update
                BEFORE UPDATE ON production_telemetry_events
                BEGIN
                    SELECT RAISE(ABORT, 'telemetry events are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_telemetry_events_no_delete
                BEFORE DELETE ON production_telemetry_events
                BEGIN
                    SELECT RAISE(ABORT, 'telemetry events are append-only');
                END;

            CREATE TABLE IF NOT EXISTS production_telemetry_rejections (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                event_id TEXT NOT NULL,
                machine TEXT NOT NULL COLLATE NOCASE,
                channel TEXT NOT NULL,
                sequence INTEGER NOT NULL,
                reading REAL NOT NULL,
                unit TEXT NOT NULL,
                run_no TEXT NOT NULL COLLATE NOCASE,
                reason TEXT NOT NULL,
                rejected_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_telemetry_rejections_reason
                ON production_telemetry_rejections(reason, rejected_at);
            CREATE TRIGGER IF NOT EXISTS trg_telemetry_rejections_no_update
                BEFORE UPDATE ON production_telemetry_rejections
                BEGIN
                    SELECT RAISE(ABORT, 'telemetry rejections are append-only');
                END;
            CREATE TRIGGER IF NOT EXISTS trg_telemetry_rejections_no_delete
                BEFORE DELETE ON production_telemetry_rejections
                BEGIN
                    SELECT RAISE(ABORT, 'telemetry rejections are append-only');
                END;
            """),
        new(29, "ops_request_errors", new[] { "ops_request_errors" }, """
            CREATE TABLE IF NOT EXISTS ops_request_errors (
                day TEXT NOT NULL,
                route TEXT NOT NULL,
                status INTEGER NOT NULL,
                count INTEGER NOT NULL,
                last_at TEXT NOT NULL,
                last_ref TEXT NOT NULL DEFAULT '',
                PRIMARY KEY (day, route, status)
            );
            CREATE INDEX IF NOT EXISTS idx_ops_request_errors_day
                ON ops_request_errors(day);
            """),
    };

    public static int LatestVersion => All[All.Count - 1].Version;

    public static string FormatName(int version, string name)
        => $"{version:D4} · {name.Replace('_', ' ')}";

    /// <summary>
    /// Applies every schema migration not yet recorded in schema_migrations.
    /// The runner is shared by every store on the tenant database so each
    /// feature can demand an up-to-date schema without depending on another
    /// feature's entry point.
    /// </summary>
    public static void ApplyPending(ITenantSqlDatabase db, Func<DateTimeOffset> clock)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);

        db.Exec(SchemaTableSql);

        var applied = new HashSet<int>();
        foreach (var row in db.Exec("SELECT version FROM schema_migrations ORDER BY version").Rows)
        {
            applied.Add((int)row.GetInt64("version"));
        }

        foreach (var migration in All)
        {
            if (applied.Contains(migration.Version))
            {
                continue;
            }

            db.Exec(migration.Sql);
            db.Exec(
                "INSERT INTO schema_migrations(version, name, applied_at) VALUES (?, ?, ?)",
                migration.Version,
                migration.Name,
                clock().ToString("O"));
        }
    }

    /// <summary>
    /// The schema-owned table names including schema_migrations itself.
    /// Durable Object SQLite also holds host-internal tables; health counts
    /// only what the tenant schema declares.
    /// </summary>
    public static IReadOnlyCollection<string> OwnedTables()
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "schema_migrations",
        };
        foreach (var migration in All)
        {
            foreach (var table in migration.Tables)
            {
                tables.Add(table);
            }
        }
        return tables;
    }
}
