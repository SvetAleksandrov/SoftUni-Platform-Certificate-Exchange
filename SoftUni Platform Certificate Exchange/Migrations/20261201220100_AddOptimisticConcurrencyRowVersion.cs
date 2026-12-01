using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SoftUni_Platform_Certificate_Exchange.Data;

#nullable disable

namespace SoftUni_Platform_Certificate_Exchange.Migrations;

// SQL Server автоматично попълва и обновява rowversion колоните.
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261201220100_AddOptimisticConcurrencyRowVersion")]
public partial class AddOptimisticConcurrencyRowVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "RowVersion", table: "Organizations",
            type: "rowversion", rowVersion: true, nullable: false);
        migrationBuilder.AddColumn<byte[]>(
            name: "RowVersion", table: "CertificateSubmissions",
            type: "rowversion", rowVersion: true, nullable: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RowVersion", table: "Organizations");
        migrationBuilder.DropColumn(name: "RowVersion", table: "CertificateSubmissions");
    }
}
