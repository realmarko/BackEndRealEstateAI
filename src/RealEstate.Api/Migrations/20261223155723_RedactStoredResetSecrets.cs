using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class RedactStoredResetSecrets : Migration
    {
        // Data only: rows logged before query strings were stripped keep the reset link's email and token.
        // Irreversible on purpose, so Down does nothing.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, column) in new[] { ("page_views", "path"), ("error_logs", "section"), ("error_logs", "message"), ("error_logs", "stack_trace") })
            {
                migrationBuilder.Sql($"""
                    UPDATE {table}
                    SET {column} = regexp_replace({column}, '([?&](email|token)=)[^&[:space:]"]*', '\1[redactado]', 'gi')
                    WHERE {column} ~* '[?&](email|token)=';
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
