using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SekaiPlatform.Database.migrations
{
    /// <inheritdoc />
    public partial class AddClaimingSkeleton : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "claim_tasks",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    word_count = table.Column<int>(type: "integer", nullable: true),
                    deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    unlock_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_by = table.Column<long>(type: "bigint", nullable: true),
                    metadata = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_tasks", x => x.id);
                    table.UniqueConstraint("AK_claim_tasks_id_tenant_id", x => new { x.id, x.tenant_id });
                    table.CheckConstraint("CK_claim_tasks_status", "status IN ('draft', 'published', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_claim_tasks_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_tasks_user_tenants_tenant_id_created_by",
                        columns: x => new { x.tenant_id, x.created_by },
                        principalTable: "user_tenants",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_tasks_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_task_roles",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    task_id = table.Column<long>(type: "bigint", nullable: false),
                    role_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    role_label = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_task_roles", x => x.id);
                    table.UniqueConstraint("AK_claim_task_roles_id_task_id_tenant_id", x => new { x.id, x.task_id, x.tenant_id });
                    table.CheckConstraint("CK_claim_task_roles_role_key", "role_key IN ('translation_approval', 'proofreading', 'timing', 'timing_review', 'typesetting')");
                    table.ForeignKey(
                        name: "FK_claim_task_roles_claim_tasks_task_id_tenant_id",
                        columns: x => new { x.task_id, x.tenant_id },
                        principalTable: "claim_tasks",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_attempts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    task_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    arrival_sequence = table.Column<long>(type: "bigint", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    result = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    assigned_task_role_id = table.Column<long>(type: "bigint", nullable: true),
                    captcha_request_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    captcha_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    captcha_verify_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    captcha_certify_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    client_ip = table.Column<IPAddress>(type: "inet", nullable: true),
                    trace_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    client_time_offset_ms = table.Column<long>(type: "bigint", nullable: true),
                    metadata = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_attempts", x => x.id);
                    table.UniqueConstraint("AK_claim_attempts_id_task_id_tenant_id", x => new { x.id, x.task_id, x.tenant_id });
                    table.UniqueConstraint("AK_claim_attempts_id_task_id_tenant_id_user_id", x => new { x.id, x.task_id, x.tenant_id, x.user_id });
                    table.CheckConstraint("CK_claim_attempts_result", "result IN ('pending', 'succeeded', 'no_available_role', 'not_unlocked', 'captcha_failed', 'cancelled', 'forbidden', 'invalid_request')");
                    table.ForeignKey(
                        name: "FK_claim_attempts_claim_task_roles_assigned_task_role_id_task_~",
                        columns: x => new { x.assigned_task_role_id, x.task_id, x.tenant_id },
                        principalTable: "claim_task_roles",
                        principalColumns: new[] { "id", "task_id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_attempts_claim_tasks_task_id_tenant_id",
                        columns: x => new { x.task_id, x.tenant_id },
                        principalTable: "claim_tasks",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_attempts_user_tenants_tenant_id_user_id",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalTable: "user_tenants",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_attempts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_assignments",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    task_id = table.Column<long>(type: "bigint", nullable: false),
                    task_role_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    attempt_id = table.Column<long>(type: "bigint", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_assignments", x => x.id);
                    table.CheckConstraint("CK_claim_assignments_status", "status IN ('active', 'revoked')");
                    table.ForeignKey(
                        name: "FK_claim_assignments_claim_attempts_attempt_id_task_id_tenant_~",
                        columns: x => new { x.attempt_id, x.task_id, x.tenant_id, x.user_id },
                        principalTable: "claim_attempts",
                        principalColumns: new[] { "id", "task_id", "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_assignments_claim_task_roles_task_role_id_task_id_ten~",
                        columns: x => new { x.task_role_id, x.task_id, x.tenant_id },
                        principalTable: "claim_task_roles",
                        principalColumns: new[] { "id", "task_id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_assignments_claim_tasks_task_id_tenant_id",
                        columns: x => new { x.task_id, x.tenant_id },
                        principalTable: "claim_tasks",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_assignments_user_tenants_tenant_id_user_id",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalTable: "user_tenants",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_assignments_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_attempt_choices",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    attempt_id = table.Column<long>(type: "bigint", nullable: false),
                    task_id = table.Column<long>(type: "bigint", nullable: false),
                    task_role_id = table.Column<long>(type: "bigint", nullable: false),
                    preference_order = table.Column<int>(type: "integer", nullable: false),
                    result = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_attempt_choices", x => x.id);
                    table.CheckConstraint("CK_claim_attempt_choices_result", "result IN ('pending', 'assigned', 'already_claimed', 'skipped_after_assignment', 'invalid_choice')");
                    table.ForeignKey(
                        name: "FK_claim_attempt_choices_claim_attempts_attempt_id_task_id_ten~",
                        columns: x => new { x.attempt_id, x.task_id, x.tenant_id },
                        principalTable: "claim_attempts",
                        principalColumns: new[] { "id", "task_id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_attempt_choices_claim_task_roles_task_role_id_task_id~",
                        columns: x => new { x.task_role_id, x.task_id, x.tenant_id },
                        principalTable: "claim_task_roles",
                        principalColumns: new[] { "id", "task_id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claim_attempt_choices_claim_tasks_task_id_tenant_id",
                        columns: x => new { x.task_id, x.tenant_id },
                        principalTable: "claim_tasks",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_attempt_id_task_id_tenant_id_user_id",
                table: "claim_assignments",
                columns: new[] { "attempt_id", "task_id", "tenant_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_task_id_tenant_id",
                table: "claim_assignments",
                columns: new[] { "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_task_role_id",
                table: "claim_assignments",
                column: "task_role_id",
                unique: true,
                filter: "status = 'active'");

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_task_role_id_task_id_tenant_id",
                table: "claim_assignments",
                columns: new[] { "task_role_id", "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_tenant_id_user_id_assigned_at",
                table: "claim_assignments",
                columns: new[] { "tenant_id", "user_id", "assigned_at" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_assignments_user_id",
                table: "claim_assignments",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempt_choices_attempt_id_preference_order",
                table: "claim_attempt_choices",
                columns: new[] { "attempt_id", "preference_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempt_choices_attempt_id_task_id_tenant_id",
                table: "claim_attempt_choices",
                columns: new[] { "attempt_id", "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempt_choices_attempt_id_task_role_id",
                table: "claim_attempt_choices",
                columns: new[] { "attempt_id", "task_role_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempt_choices_task_id_tenant_id",
                table: "claim_attempt_choices",
                columns: new[] { "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempt_choices_task_role_id_task_id_tenant_id",
                table: "claim_attempt_choices",
                columns: new[] { "task_role_id", "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempts_assigned_task_role_id_task_id_tenant_id",
                table: "claim_attempts",
                columns: new[] { "assigned_task_role_id", "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempts_task_id_tenant_id",
                table: "claim_attempts",
                columns: new[] { "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempts_tenant_id_task_id_arrival_sequence",
                table: "claim_attempts",
                columns: new[] { "tenant_id", "task_id", "arrival_sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempts_tenant_id_user_id_created_at",
                table: "claim_attempts",
                columns: new[] { "tenant_id", "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_attempts_user_id",
                table: "claim_attempts",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_claim_task_roles_task_id_role_key",
                table: "claim_task_roles",
                columns: new[] { "task_id", "role_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_claim_task_roles_task_id_tenant_id",
                table: "claim_task_roles",
                columns: new[] { "task_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_tasks_created_by",
                table: "claim_tasks",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_claim_tasks_tenant_id_created_by",
                table: "claim_tasks",
                columns: new[] { "tenant_id", "created_by" });

            migrationBuilder.CreateIndex(
                name: "IX_claim_tasks_tenant_id_status_unlock_at",
                table: "claim_tasks",
                columns: new[] { "tenant_id", "status", "unlock_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "claim_assignments");

            migrationBuilder.DropTable(
                name: "claim_attempt_choices");

            migrationBuilder.DropTable(
                name: "claim_attempts");

            migrationBuilder.DropTable(
                name: "claim_task_roles");

            migrationBuilder.DropTable(
                name: "claim_tasks");
        }
    }
}
