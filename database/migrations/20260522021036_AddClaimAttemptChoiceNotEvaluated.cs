using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SekaiPlatform.Database.migrations
{
    /// <inheritdoc />
    public partial class AddClaimAttemptChoiceNotEvaluated : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_claim_attempt_choices_result",
                table: "claim_attempt_choices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_claim_attempt_choices_result",
                table: "claim_attempt_choices",
                sql: "result IN ('pending', 'assigned', 'already_claimed', 'skipped_after_assignment', 'not_evaluated', 'invalid_choice')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_claim_attempt_choices_result",
                table: "claim_attempt_choices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_claim_attempt_choices_result",
                table: "claim_attempt_choices",
                sql: "result IN ('pending', 'assigned', 'already_claimed', 'skipped_after_assignment', 'invalid_choice')");
        }
    }
}
