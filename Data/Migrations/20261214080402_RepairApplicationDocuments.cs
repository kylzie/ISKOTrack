using Microsoft.EntityFrameworkCore.Migrations;

namespace ISKOTrack.Data.Migrations;

public partial class RepairApplicationDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.Applications', N'U') IS NULL
                OR OBJECT_ID(N'dbo.ScholarshipRequirements', N'U') IS NULL
                OR OBJECT_ID(N'dbo.StudentProfiles', N'U') IS NULL
                THROW 51000, 'Missing prerequisite tables. Check the database.', 1;

            IF OBJECT_ID(N'dbo.ApplicationDocuments', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ApplicationDocuments (
                    ApplicationDocumentId int IDENTITY NOT NULL CONSTRAINT PK_ApplicationDocuments PRIMARY KEY,
                    ApplicationId int NOT NULL,
                    RequirementId int NOT NULL,
                    OriginalFileName nvarchar(255) NOT NULL,
                    StoredFilePath nvarchar(500) NOT NULL,
                    ContentType nvarchar(100) NOT NULL,
                    FileSizeBytes bigint NOT NULL,
                    UploadedAtUtc datetime2 NOT NULL,
                    Status nvarchar(20) NOT NULL,
                    AdminRemarks nvarchar(1000) NULL,
                    CONSTRAINT FK_ApplicationDocuments_Applications_ApplicationId
                        FOREIGN KEY (ApplicationId) REFERENCES dbo.Applications(ApplicationId) ON DELETE CASCADE,
                    CONSTRAINT FK_ApplicationDocuments_ScholarshipRequirements_RequirementId
                        FOREIGN KEY (RequirementId) REFERENCES dbo.ScholarshipRequirements(RequirementId)
                );

                CREATE UNIQUE INDEX IX_ApplicationDocuments_ApplicationId_RequirementId
                    ON dbo.ApplicationDocuments(ApplicationId, RequirementId);

                CREATE INDEX IX_ApplicationDocuments_RequirementId
                    ON dbo.ApplicationDocuments(RequirementId);
            END;

            IF COL_LENGTH(N'dbo.StudentProfiles', N'MemberId') IS NULL
                ALTER TABLE dbo.StudentProfiles ADD MemberId nvarchar(20) NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve tables and columns which may predate this repair.
    }
}
