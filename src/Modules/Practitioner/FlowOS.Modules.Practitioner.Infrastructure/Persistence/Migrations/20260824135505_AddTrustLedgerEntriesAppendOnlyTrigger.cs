// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    // DEC-054 (#1301, P0) — invariant 6 (immutable append-only ledger) enforced as a third
    // defense-in-depth layer at the DB, alongside domain record-immutability and the append-only
    // repository. Blocks every DELETE and every UPDATE on trust_ledger_entries except the DEC-055
    // sentinel-swap UPDATE (subject_refs / signaller_subject_ref only, nothing else touched).
    public partial class AddTrustLedgerEntriesAppendOnlyTrigger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION practitioner.trust_ledger_entries_append_only()
                RETURNS trigger AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'trust_ledger_entries is append-only: DELETE is not permitted (DEC-054)';
                    END IF;

                    -- DEC-055: the sole permitted UPDATE swaps subject_refs / signaller_subject_ref
                    -- (the Art.17 anonymisation sentinel swap) and touches nothing else on the row.
                    IF NEW.id IS DISTINCT FROM OLD.id
                       OR NEW.trust_ledger_id IS DISTINCT FROM OLD.trust_ledger_id
                       OR NEW.act_type IS DISTINCT FROM OLD.act_type
                       OR NEW.base_delta IS DISTINCT FROM OLD.base_delta
                       OR NEW.multiplier IS DISTINCT FROM OLD.multiplier
                       OR NEW.weight_version IS DISTINCT FROM OLD.weight_version
                       OR NEW.occurred_at IS DISTINCT FROM OLD.occurred_at
                       OR NEW.discipline_name IS DISTINCT FROM OLD.discipline_name
                       OR NEW.act_role IS DISTINCT FROM OLD.act_role
                       OR NEW.edge_kind IS DISTINCT FROM OLD.edge_kind
                    THEN
                        RAISE EXCEPTION 'trust_ledger_entries is append-only: UPDATE may only swap subject_refs/signaller_subject_ref (DEC-054/DEC-055)';
                    END IF;

                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trust_ledger_entries_append_only
                BEFORE UPDATE OR DELETE ON practitioner.trust_ledger_entries
                FOR EACH ROW EXECUTE FUNCTION practitioner.trust_ledger_entries_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trust_ledger_entries_append_only ON practitioner.trust_ledger_entries;
                DROP FUNCTION IF EXISTS practitioner.trust_ledger_entries_append_only();
                """);
        }
    }
}
