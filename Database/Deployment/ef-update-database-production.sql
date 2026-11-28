IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [BackupHistory] (
        [Id] nvarchar(450) NOT NULL,
        [FileName] nvarchar(max) NOT NULL,
        [FileSize] bigint NOT NULL,
        [CollectionsJson] nvarchar(max) NOT NULL,
        [TotalDocuments] int NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [DurationSeconds] float NOT NULL,
        [Status] nvarchar(max) NOT NULL,
        [Source] nvarchar(max) NOT NULL,
        [ErrorMessage] nvarchar(max) NULL,
        CONSTRAINT [PK_BackupHistory] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Buildings] (
        [Id] nvarchar(450) NOT NULL,
        [BuildingNumber] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [AdminPin] nvarchar(max) NOT NULL,
        [DataVersion] nvarchar(max) NOT NULL,
        [LogoUrl] nvarchar(max) NOT NULL,
        [AdminWhatsapp] nvarchar(max) NOT NULL,
        [PaymentLabel] nvarchar(max) NOT NULL,
        [PaymentAccountNumber] nvarchar(max) NOT NULL,
        [PaymentPhone] nvarchar(max) NOT NULL,
        [PaymentNotes] nvarchar(max) NOT NULL,
        [RowVersion] rowversion NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        CONSTRAINT [PK_Buildings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [GlobalSettings] (
        [Id] nvarchar(450) NOT NULL,
        [AppName] nvarchar(max) NOT NULL,
        [DefaultLanguage] nvarchar(max) NOT NULL,
        [WhatsappApiToken] nvarchar(max) NOT NULL,
        [WhatsappPhoneId] nvarchar(max) NOT NULL,
        [CloudinaryCloudName] nvarchar(max) NOT NULL,
        [CloudinaryApiKey] nvarchar(max) NOT NULL,
        [EnablePolls] bit NOT NULL,
        [EnableMaintenance] bit NOT NULL,
        [EnableOcr] bit NOT NULL,
        [EnableQrAccess] bit NOT NULL,
        [EnableWhatsApp] bit NOT NULL,
        [SessionTimeoutDays] int NOT NULL,
        [MaxPinAttempts] int NOT NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [StorageMode] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_GlobalSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Presence] (
        [Uid] nvarchar(450) NOT NULL,
        [BuildingId] nvarchar(max) NULL,
        [ApartmentId] nvarchar(max) NULL,
        [LastSeen] datetime2(3) NOT NULL,
        CONSTRAINT [PK_Presence] PRIMARY KEY ([Uid])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [QrUsages] (
        [Id] nvarchar(128) NOT NULL,
        [TokenId] nvarchar(128) NOT NULL,
        [UseCount] int NOT NULL,
        [FirstUsedAt] nvarchar(max) NOT NULL,
        [LastUsedAt] nvarchar(max) NOT NULL,
        [DeviceFingerprint] nvarchar(max) NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        CONSTRAINT [PK_QrUsages] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [ScheduledBackupSettings] (
        [Id] nvarchar(450) NOT NULL,
        [Enabled] bit NOT NULL,
        [Frequency] nvarchar(max) NOT NULL,
        [Hour] int NOT NULL,
        [DayOfWeek] int NULL,
        [DayOfMonth] int NULL,
        [CollectionsJson] nvarchar(max) NOT NULL,
        [MaxBackupsToKeep] int NOT NULL,
        [LastRunAt] datetime2(0) NULL,
        [LastRunStatus] nvarchar(max) NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        CONSTRAINT [PK_ScheduledBackupSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [SyncPendingChanges] (
        [Id] bigint NOT NULL IDENTITY,
        [EntityType] nvarchar(450) NOT NULL,
        [EntityId] nvarchar(450) NOT NULL,
        [Operation] nvarchar(max) NOT NULL,
        [Payload] nvarchar(max) NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [Applied] bit NOT NULL,
        [AppliedAt] datetime2(0) NULL,
        [RetryCount] int NOT NULL,
        [ErrorMessage] nvarchar(max) NULL,
        CONSTRAINT [PK_SyncPendingChanges] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Uid] nvarchar(450) NOT NULL,
        [Email] nvarchar(max) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [Phone] nvarchar(max) NOT NULL,
        [Whatsapp] nvarchar(max) NOT NULL,
        [Pin] nvarchar(max) NOT NULL,
        [PhotoUrl] nvarchar(max) NOT NULL,
        [Role] nvarchar(max) NOT NULL,
        [IsDisabled] bit NOT NULL,
        [DisabledReason] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [LastLoginAt] datetime2(0) NULL,
        [CreatedAt] datetime2(0) NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Uid])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLog] (
        [AuditId] bigint NOT NULL IDENTITY,
        [SourceId] nvarchar(max) NULL,
        [BuildingId] nvarchar(450) NULL,
        [Ts] datetime2(0) NOT NULL,
        [Action] nvarchar(max) NOT NULL,
        [Label] nvarchar(max) NOT NULL,
        [Actor] nvarchar(max) NOT NULL,
        [ActorRole] nvarchar(max) NOT NULL,
        [Details] nvarchar(max) NOT NULL,
        [MonthKey] nvarchar(max) NOT NULL,
        [BuildingNumber] nvarchar(max) NULL,
        [AptNumber] int NULL,
        [ApartmentId] nvarchar(64) NULL,
        [Severity] nvarchar(20) NOT NULL DEFAULT N'info',
        CONSTRAINT [PK_AuditLog] PRIMARY KEY ([AuditId]),
        CONSTRAINT [FK_AuditLog_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [BuildingSettings] (
        [BuildingId] nvarchar(450) NOT NULL,
        [DisplayName] nvarchar(max) NOT NULL,
        [Address] nvarchar(max) NOT NULL,
        [WhatsappNumber] nvarchar(max) NOT NULL,
        [InvoiceDayOfMonth] int NOT NULL,
        [ExpenseDistribution] nvarchar(max) NOT NULL,
        [VotingQuorumPercent] int NOT NULL,
        [Currency] nvarchar(max) NOT NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        CONSTRAINT [PK_BuildingSettings] PRIMARY KEY ([BuildingId]),
        CONSTRAINT [FK_BuildingSettings_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Dvrs] (
        [Id] nvarchar(450) NOT NULL,
        [BuildingId] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [IpAddress] nvarchar(max) NOT NULL,
        [Port] int NOT NULL,
        [Brand] nvarchar(max) NOT NULL,
        [Username] nvarchar(max) NOT NULL,
        [PasswordEncrypted] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [UpdatedAt] datetime2(0) NULL,
        CONSTRAINT [PK_Dvrs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Dvrs_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [FinancialCategories] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Kind] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [Color] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_FinancialCategories] PRIMARY KEY ([BuildingId], [Kind], [Id]),
        CONSTRAINT [FK_FinancialCategories_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Floors] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Label] nvarchar(max) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_Floors] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Floors_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [MaintenanceRecords] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Title] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [MaintenanceDate] date NOT NULL,
        [Cost] decimal(18,2) NOT NULL,
        [Vendor] nvarchar(max) NOT NULL,
        [Status] nvarchar(max) NOT NULL,
        [CreatedBy] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [AddedToExpense] bit NOT NULL,
        [AddedToExpenseAt] datetime2(0) NULL,
        CONSTRAINT [PK_MaintenanceRecords] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_MaintenanceRecords_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Polls] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Question] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [CreatedBy] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [Deadline] datetime2(0) NULL,
        [IsClosed] bit NOT NULL,
        CONSTRAINT [PK_Polls] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Polls_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [BuildingAdmins] (
        [BuildingId] nvarchar(450) NOT NULL,
        [AdminUid] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_BuildingAdmins] PRIMARY KEY ([BuildingId], [AdminUid]),
        CONSTRAINT [FK_BuildingAdmins_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_BuildingAdmins_Users_AdminUid] FOREIGN KEY ([AdminUid]) REFERENCES [Users] ([Uid]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [UserPermissions] (
        [Uid] nvarchar(450) NOT NULL,
        [Permission] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_UserPermissions] PRIMARY KEY ([Uid], [Permission]),
        CONSTRAINT [FK_UserPermissions_Users_Uid] FOREIGN KEY ([Uid]) REFERENCES [Users] ([Uid]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Cameras] (
        [Id] nvarchar(450) NOT NULL,
        [DvrId] nvarchar(450) NOT NULL,
        [BuildingId] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [Channel] int NOT NULL,
        [RtspPath] nvarchar(max) NOT NULL,
        [HlsUrl] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        CONSTRAINT [PK_Cameras] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Cameras_Dvrs_DvrId] FOREIGN KEY ([DvrId]) REFERENCES [Dvrs] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Expenses] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [MonthKey] nvarchar(max) NOT NULL,
        [CategoryId] nvarchar(450) NULL,
        [CategoryKind] nvarchar(450) NOT NULL,
        [Note] nvarchar(max) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [ExpenseDate] date NOT NULL,
        [ReceiptUrl] nvarchar(max) NULL,
        CONSTRAINT [PK_Expenses] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Expenses_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Expenses_FinancialCategories_BuildingId_CategoryKind_CategoryId] FOREIGN KEY ([BuildingId], [CategoryKind], [CategoryId]) REFERENCES [FinancialCategories] ([BuildingId], [Kind], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Revenues] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [MonthKey] nvarchar(max) NOT NULL,
        [CategoryId] nvarchar(450) NULL,
        [CategoryKind] nvarchar(450) NOT NULL,
        [Note] nvarchar(max) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [RevenueDate] date NOT NULL,
        CONSTRAINT [PK_Revenues] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Revenues_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Revenues_FinancialCategories_BuildingId_CategoryKind_CategoryId] FOREIGN KEY ([BuildingId], [CategoryKind], [CategoryId]) REFERENCES [FinancialCategories] ([BuildingId], [Kind], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Apartments] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [FloorId] nvarchar(450) NOT NULL,
        [Number] int NOT NULL,
        [Owner] nvarchar(max) NOT NULL,
        [Phone] nvarchar(max) NOT NULL,
        [Email] nvarchar(max) NOT NULL,
        [MonthlyFee] decimal(18,2) NOT NULL,
        [Pin] nvarchar(max) NOT NULL,
        [IsClosed] bit NOT NULL,
        [Label] nvarchar(max) NOT NULL,
        [Notes] nvarchar(max) NOT NULL,
        [OpenDate] date NULL,
        [CloseDate] date NULL,
        [IsDisabled] bit NOT NULL,
        [DisabledReason] nvarchar(max) NOT NULL,
        [Language] nvarchar(max) NOT NULL,
        [NotifyWhatsApp] bit NOT NULL,
        [NotifyEmail] bit NOT NULL,
        [NotifyInApp] bit NOT NULL,
        [PreferredPaymentMethod] nvarchar(max) NOT NULL,
        [SettingsUpdatedAt] datetime2(0) NULL,
        [SettingsUpdatedBy] nvarchar(max) NULL,
        CONSTRAINT [PK_Apartments] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Apartments_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Apartments_Floors_BuildingId_FloorId] FOREIGN KEY ([BuildingId], [FloorId]) REFERENCES [Floors] ([BuildingId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [PollOptions] (
        [BuildingId] nvarchar(450) NOT NULL,
        [PollId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Text] nvarchar(max) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_PollOptions] PRIMARY KEY ([BuildingId], [PollId], [Id]),
        CONSTRAINT [FK_PollOptions_Polls_BuildingId_PollId] FOREIGN KEY ([BuildingId], [PollId]) REFERENCES [Polls] ([BuildingId], [Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Deposits] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [MonthKey] nvarchar(max) NOT NULL,
        [Number] nvarchar(max) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Note] nvarchar(max) NOT NULL,
        [Status] nvarchar(max) NOT NULL,
        [ReceiptUrl] nvarchar(max) NULL,
        [ReceiptPath] nvarchar(max) NULL,
        [ReceiptFileName] nvarchar(max) NULL,
        [ReceiptFileSize] bigint NULL,
        [ReceiptFileType] nvarchar(max) NULL,
        [ReceiptSuccess] bit NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [CreatedBy] nvarchar(max) NOT NULL,
        [ConfirmedAt] datetime2(0) NULL,
        [ConfirmedBy] nvarchar(max) NULL,
        [CancelledAt] datetime2(0) NULL,
        [CancelledBy] nvarchar(max) NULL,
        [CancelledReason] nvarchar(max) NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        [UpdateReason] nvarchar(max) NULL,
        CONSTRAINT [PK_Deposits] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Deposits_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_Deposits_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [MonthlyApartmentShares] (
        [BuildingId] nvarchar(450) NOT NULL,
        [MonthKey] nvarchar(450) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [ExpenseShare] decimal(18,2) NOT NULL,
        [RevenueShare] decimal(18,2) NOT NULL,
        [CarryOver] decimal(18,2) NOT NULL,
        CONSTRAINT [PK_MonthlyApartmentShares] PRIMARY KEY ([BuildingId], [MonthKey], [ApartmentId]),
        CONSTRAINT [FK_MonthlyApartmentShares_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_MonthlyApartmentShares_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Notifications] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [Ts] datetime2(0) NOT NULL,
        [RecipientType] nvarchar(max) NOT NULL,
        [RecipientApartmentId] nvarchar(450) NULL,
        [Type] nvarchar(max) NOT NULL,
        [Icon] nvarchar(max) NOT NULL,
        [Title] nvarchar(max) NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [IsRead] bit NOT NULL,
        [ReadAt] datetime2(0) NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_Notifications_Apartments_BuildingId_RecipientApartmentId] FOREIGN KEY ([BuildingId], [RecipientApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_Notifications_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [QrTokens] (
        [Uid] nvarchar(450) NOT NULL,
        [BuildingId] nvarchar(450) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [ExpiresAt] datetime2(3) NOT NULL,
        [UseType] nvarchar(max) NOT NULL,
        [IssuedAt] datetime2(3) NOT NULL,
        [CreatedBy] nvarchar(max) NOT NULL,
        [IsUsed] bit NOT NULL,
        [UsedAt] datetime2(0) NULL,
        [UsedBy] nvarchar(max) NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        CONSTRAINT [PK_QrTokens] PRIMARY KEY ([Uid]),
        CONSTRAINT [FK_QrTokens_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_QrTokens_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [Residents] (
        [Id] nvarchar(450) NOT NULL,
        [Uid] nvarchar(450) NOT NULL,
        [BuildingId] nvarchar(450) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [Phone] nvarchar(450) NOT NULL,
        [Whatsapp] nvarchar(max) NOT NULL,
        [Email] nvarchar(max) NOT NULL,
        [PhotoUrl] nvarchar(max) NOT NULL,
        [PinHash] nvarchar(max) NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [IsActive] bit NOT NULL,
        [IsDisabled] bit NOT NULL,
        [DisabledReason] nvarchar(max) NOT NULL,
        [IsOwner] bit NOT NULL,
        [IsPrimary] bit NOT NULL,
        [LastLoginAt] datetime2(0) NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [CreatedBy] nvarchar(max) NULL,
        [UpdatedAt] datetime2(0) NULL,
        [UpdatedBy] nvarchar(max) NULL,
        CONSTRAINT [PK_Residents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Residents_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [WalletAdjustments] (
        [BuildingId] nvarchar(450) NOT NULL,
        [Id] nvarchar(450) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Reason] nvarchar(max) NOT NULL,
        [MonthKey] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2(0) NOT NULL,
        [CreatedBy] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_WalletAdjustments] PRIMARY KEY ([BuildingId], [Id]),
        CONSTRAINT [FK_WalletAdjustments_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_WalletAdjustments_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [PollVotes] (
        [BuildingId] nvarchar(450) NOT NULL,
        [PollId] nvarchar(450) NOT NULL,
        [ApartmentId] nvarchar(450) NOT NULL,
        [OptionId] nvarchar(450) NOT NULL,
        [VotedAt] datetime2(0) NOT NULL,
        CONSTRAINT [PK_PollVotes] PRIMARY KEY ([BuildingId], [PollId], [ApartmentId]),
        CONSTRAINT [FK_PollVotes_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_PollVotes_PollOptions_BuildingId_PollId_OptionId] FOREIGN KEY ([BuildingId], [PollId], [OptionId]) REFERENCES [PollOptions] ([BuildingId], [PollId], [Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE TABLE [DepositEditHistory] (
        [EditId] bigint NOT NULL IDENTITY,
        [BuildingId] nvarchar(450) NOT NULL,
        [DepositId] nvarchar(450) NOT NULL,
        [Ts] datetime2(0) NOT NULL,
        [ByUser] nvarchar(max) NOT NULL,
        [Reason] nvarchar(max) NOT NULL,
        [OldAmount] decimal(18,2) NOT NULL,
        [NewAmount] decimal(18,2) NOT NULL,
        [OldNote] nvarchar(max) NOT NULL,
        [NewNote] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_DepositEditHistory] PRIMARY KEY ([EditId]),
        CONSTRAINT [FK_DepositEditHistory_Deposits_BuildingId_DepositId] FOREIGN KEY ([BuildingId], [DepositId]) REFERENCES [Deposits] ([BuildingId], [Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Apartments_BuildingId_FloorId] ON [Apartments] ([BuildingId], [FloorId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Apartments_BuildingId_Number] ON [Apartments] ([BuildingId], [Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLog_ApartmentId_Ts] ON [AuditLog] ([ApartmentId], [Ts]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLog_BuildingId_Ts] ON [AuditLog] ([BuildingId], [Ts]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BuildingAdmins_AdminUid] ON [BuildingAdmins] ([AdminUid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Buildings_BuildingNumber] ON [Buildings] ([BuildingNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Cameras_BuildingId] ON [Cameras] ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Cameras_DvrId_Channel] ON [Cameras] ([DvrId], [Channel]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_DepositEditHistory_BuildingId_DepositId] ON [DepositEditHistory] ([BuildingId], [DepositId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Deposits_BuildingId_ApartmentId] ON [Deposits] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Dvrs_BuildingId] ON [Dvrs] ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MonthlyApartmentShares_BuildingId_ApartmentId] ON [MonthlyApartmentShares] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Notifications_BuildingId_RecipientApartmentId] ON [Notifications] ([BuildingId], [RecipientApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PollVotes_BuildingId_ApartmentId] ON [PollVotes] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes] ([BuildingId], [PollId], [OptionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QrTokens_BuildingId_ApartmentId] ON [QrTokens] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QrUsages_CreatedAt] ON [QrUsages] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QrUsages_TokenId] ON [QrUsages] ([TokenId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Residents_ApartmentId] ON [Residents] ([ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Residents_BuildingId] ON [Residents] ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Residents_BuildingId_ApartmentId] ON [Residents] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Residents_BuildingId_Phone] ON [Residents] ([BuildingId], [Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Residents_Phone] ON [Residents] ([Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Residents_Uid] ON [Residents] ([Uid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SyncPendingChanges_Applied_CreatedAt] ON [SyncPendingChanges] ([Applied], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SyncPendingChanges_EntityType_EntityId] ON [SyncPendingChanges] ([EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_WalletAdjustments_BuildingId_ApartmentId] ON [WalletAdjustments] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116120818_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261116120818_InitialCreate', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    SET NOCOUNT ON;
    DECLARE @constraintName sysname;
    DECLARE @matches int;
    DECLARE @sql nvarchar(max);
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Apartments -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Apartments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Floors') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'FloorId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Apartments -> dbo.Floors.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Apartments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.AuditLog') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 2 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.AuditLog -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[AuditLog] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.BuildingAdmins') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.BuildingAdmins -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BuildingAdmins] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.BuildingAdmins') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Users') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'AdminUid' AND rc.name=N'Uid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.BuildingAdmins -> dbo.Users.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BuildingAdmins] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.BuildingSettings') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.BuildingSettings -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BuildingSettings] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Cameras') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Dvrs') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'DvrId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Cameras -> dbo.Dvrs.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Cameras] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.DepositEditHistory') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Deposits') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'DepositId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.DepositEditHistory -> dbo.Deposits.', 1;
    SET @sql = N'ALTER TABLE [dbo].[DepositEditHistory] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Deposits') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Deposits -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Deposits] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Deposits') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Deposits -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Deposits] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Dvrs') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Dvrs -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Dvrs] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Expenses') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Expenses -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Expenses] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Expenses') AND fk.referenced_object_id = OBJECT_ID(N'dbo.FinancialCategories') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 3 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'CategoryKind' AND rc.name=N'Kind') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=3 AND pc.name=N'CategoryId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Expenses -> dbo.FinancialCategories.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Expenses] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.FinancialCategories') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.FinancialCategories -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[FinancialCategories] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Floors') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Floors -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Floors] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.MaintenanceRecords') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.MaintenanceRecords -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[MaintenanceRecords] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.MonthlyApartmentShares') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.MonthlyApartmentShares -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[MonthlyApartmentShares] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.MonthlyApartmentShares') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.MonthlyApartmentShares -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[MonthlyApartmentShares] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Notifications') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'RecipientApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Notifications -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Notifications] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Notifications') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Notifications -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Notifications] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.PollOptions') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Polls') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'PollId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.PollOptions -> dbo.Polls.', 1;
    SET @sql = N'ALTER TABLE [dbo].[PollOptions] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Polls') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Polls -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Polls] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.PollVotes') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.PollVotes -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[PollVotes] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.PollVotes') AND fk.referenced_object_id = OBJECT_ID(N'dbo.PollOptions') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 3 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'PollId' AND rc.name=N'PollId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=3 AND pc.name=N'OptionId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.PollVotes -> dbo.PollOptions.', 1;
    SET @sql = N'ALTER TABLE [dbo].[PollVotes] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.QrTokens') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.QrTokens -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[QrTokens] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.QrTokens') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.QrTokens -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[QrTokens] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Residents') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Residents -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Residents] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Revenues') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Revenues -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Revenues] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Revenues') AND fk.referenced_object_id = OBJECT_ID(N'dbo.FinancialCategories') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 3 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'CategoryKind' AND rc.name=N'Kind') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=3 AND pc.name=N'CategoryId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.Revenues -> dbo.FinancialCategories.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Revenues] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.UserPermissions') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Users') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'Uid' AND rc.name=N'Uid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.UserPermissions -> dbo.Users.', 1;
    SET @sql = N'ALTER TABLE [dbo].[UserPermissions] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.WalletAdjustments') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Apartments') AND fk.delete_referential_action = 0 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 2 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=2 AND pc.name=N'ApartmentId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.WalletAdjustments -> dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[WalletAdjustments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(fk.name) FROM sys.foreign_keys fk WHERE fk.parent_object_id = OBJECT_ID(N'dbo.WalletAdjustments') AND fk.referenced_object_id = OBJECT_ID(N'dbo.Buildings') AND fk.delete_referential_action = 1 AND fk.is_disabled = 0 AND fk.is_not_trusted = 0 AND (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id=fk.object_id) = 1 AND EXISTS (SELECT 1 FROM sys.foreign_key_columns fkc JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE fkc.constraint_object_id=fk.object_id AND fkc.constraint_column_id=1 AND pc.name=N'BuildingId' AND rc.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one FK: dbo.WalletAdjustments -> dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[WalletAdjustments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    -- Drop only the 26 primary keys whose key columns change.
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Apartments') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Apartments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Apartments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.BackupHistory') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.BackupHistory.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BackupHistory] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.BuildingAdmins') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'AdminUid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.BuildingAdmins.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BuildingAdmins] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Buildings') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Buildings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Buildings] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.BuildingSettings') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.BuildingSettings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[BuildingSettings] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Cameras') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Cameras.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Cameras] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Deposits') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Deposits.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Deposits] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Dvrs') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Dvrs.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Dvrs] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Expenses') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Expenses.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Expenses] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.FinancialCategories') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=3 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Kind') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=3 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.FinancialCategories.', 1;
    SET @sql = N'ALTER TABLE [dbo].[FinancialCategories] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Floors') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Floors.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Floors] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.GlobalSettings') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.GlobalSettings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[GlobalSettings] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.MaintenanceRecords') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.MaintenanceRecords.', 1;
    SET @sql = N'ALTER TABLE [dbo].[MaintenanceRecords] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.MonthlyApartmentShares') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=3 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'MonthKey') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=3 AND c.name=N'ApartmentId');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.MonthlyApartmentShares.', 1;
    SET @sql = N'ALTER TABLE [dbo].[MonthlyApartmentShares] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Notifications') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Notifications.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Notifications] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.PollOptions') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=3 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'PollId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=3 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.PollOptions.', 1;
    SET @sql = N'ALTER TABLE [dbo].[PollOptions] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Polls') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Polls.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Polls] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.PollVotes') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=3 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'PollId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=3 AND c.name=N'ApartmentId');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.PollVotes.', 1;
    SET @sql = N'ALTER TABLE [dbo].[PollVotes] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Presence') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Uid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Presence.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Presence] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.QrTokens') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Uid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.QrTokens.', 1;
    SET @sql = N'ALTER TABLE [dbo].[QrTokens] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Residents') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Residents.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Residents] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Revenues') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Revenues.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Revenues] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.ScheduledBackupSettings') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.ScheduledBackupSettings.', 1;
    SET @sql = N'ALTER TABLE [dbo].[ScheduledBackupSettings] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.UserPermissions') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Uid') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Permission');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.UserPermissions.', 1;
    SET @sql = N'ALTER TABLE [dbo].[UserPermissions] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.Users') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=1 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'Uid');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.Users.', 1;
    SET @sql = N'ALTER TABLE [dbo].[Users] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;
    SET @constraintName = NULL; SET @matches = 0;
    SELECT @matches = COUNT(*), @constraintName = MAX(kc.name) FROM sys.key_constraints kc WHERE kc.type='PK' AND kc.parent_object_id=OBJECT_ID(N'dbo.WalletAdjustments') AND (SELECT COUNT(*) FROM sys.index_columns ix WHERE ix.object_id=kc.parent_object_id AND ix.index_id=kc.unique_index_id AND ix.key_ordinal > 0)=2 AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=1 AND c.name=N'BuildingId') AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal=2 AND c.name=N'Id');
    IF @matches <> 1 THROW 51000, N'Phase04 expected exactly one PK on dbo.WalletAdjustments.', 1;
    SET @sql = N'ALTER TABLE [dbo].[WalletAdjustments] DROP CONSTRAINT ' + QUOTENAME(@constraintName); EXEC sys.sp_executesql @sql;

END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletAdjustments]') AND [c].[name] = N'MonthKey');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [WalletAdjustments] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [WalletAdjustments] ALTER COLUMN [MonthKey] char(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_WalletAdjustments_BuildingId_ApartmentId] ON [WalletAdjustments];
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletAdjustments]') AND [c].[name] = N'ApartmentId');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [WalletAdjustments] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [WalletAdjustments] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_WalletAdjustments_BuildingId_ApartmentId] ON [WalletAdjustments] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletAdjustments]') AND [c].[name] = N'Id');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [WalletAdjustments] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [WalletAdjustments] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_WalletAdjustments_BuildingId_ApartmentId] ON [WalletAdjustments];
    DECLARE @var3 nvarchar(max);
    SELECT @var3 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletAdjustments]') AND [c].[name] = N'BuildingId');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [WalletAdjustments] DROP CONSTRAINT ' + @var3 + ';');
    ALTER TABLE [WalletAdjustments] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_WalletAdjustments_BuildingId_ApartmentId] ON [WalletAdjustments] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var4 nvarchar(max);
    SELECT @var4 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Users]') AND [c].[name] = N'Uid');
    IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [Users] DROP CONSTRAINT ' + @var4 + ';');
    ALTER TABLE [Users] ALTER COLUMN [Uid] nvarchar(128) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var5 nvarchar(max);
    SELECT @var5 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[UserPermissions]') AND [c].[name] = N'Permission');
    IF @var5 IS NOT NULL EXEC(N'ALTER TABLE [UserPermissions] DROP CONSTRAINT ' + @var5 + ';');
    ALTER TABLE [UserPermissions] ALTER COLUMN [Permission] nvarchar(60) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var6 nvarchar(max);
    SELECT @var6 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[UserPermissions]') AND [c].[name] = N'Uid');
    IF @var6 IS NOT NULL EXEC(N'ALTER TABLE [UserPermissions] DROP CONSTRAINT ' + @var6 + ';');
    ALTER TABLE [UserPermissions] ALTER COLUMN [Uid] nvarchar(128) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var7 nvarchar(max);
    SELECT @var7 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ScheduledBackupSettings]') AND [c].[name] = N'Id');
    IF @var7 IS NOT NULL EXEC(N'ALTER TABLE [ScheduledBackupSettings] DROP CONSTRAINT ' + @var7 + ';');
    ALTER TABLE [ScheduledBackupSettings] ALTER COLUMN [Id] nvarchar(20) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var8 nvarchar(max);
    SELECT @var8 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Revenues]') AND [c].[name] = N'MonthKey');
    IF @var8 IS NOT NULL EXEC(N'ALTER TABLE [Revenues] DROP CONSTRAINT ' + @var8 + ';');
    ALTER TABLE [Revenues] ALTER COLUMN [MonthKey] char(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues];
    DECLARE @var9 nvarchar(max);
    SELECT @var9 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Revenues]') AND [c].[name] = N'CategoryKind');
    IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [Revenues] DROP CONSTRAINT ' + @var9 + ';');
    ALTER TABLE [Revenues] ALTER COLUMN [CategoryKind] nvarchar(10) NOT NULL;
    CREATE INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues];
    DECLARE @var10 nvarchar(max);
    SELECT @var10 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Revenues]') AND [c].[name] = N'CategoryId');
    IF @var10 IS NOT NULL EXEC(N'ALTER TABLE [Revenues] DROP CONSTRAINT ' + @var10 + ';');
    ALTER TABLE [Revenues] ALTER COLUMN [CategoryId] nvarchar(64) NULL;
    CREATE INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var11 nvarchar(max);
    SELECT @var11 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Revenues]') AND [c].[name] = N'Id');
    IF @var11 IS NOT NULL EXEC(N'ALTER TABLE [Revenues] DROP CONSTRAINT ' + @var11 + ';');
    ALTER TABLE [Revenues] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues];
    DECLARE @var12 nvarchar(max);
    SELECT @var12 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Revenues]') AND [c].[name] = N'BuildingId');
    IF @var12 IS NOT NULL EXEC(N'ALTER TABLE [Revenues] DROP CONSTRAINT ' + @var12 + ';');
    ALTER TABLE [Revenues] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Revenues_BuildingId_CategoryKind_CategoryId] ON [Revenues] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Residents_Uid] ON [Residents];
    DECLARE @var13 nvarchar(max);
    SELECT @var13 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Residents]') AND [c].[name] = N'Uid');
    IF @var13 IS NOT NULL EXEC(N'ALTER TABLE [Residents] DROP CONSTRAINT ' + @var13 + ';');
    ALTER TABLE [Residents] ALTER COLUMN [Uid] nvarchar(128) NOT NULL;
    CREATE UNIQUE INDEX [IX_Residents_Uid] ON [Residents] ([Uid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Residents_BuildingId] ON [Residents];
    DROP INDEX [IX_Residents_BuildingId_ApartmentId] ON [Residents];
    DROP INDEX [IX_Residents_BuildingId_Phone] ON [Residents];
    DECLARE @var14 nvarchar(max);
    SELECT @var14 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Residents]') AND [c].[name] = N'BuildingId');
    IF @var14 IS NOT NULL EXEC(N'ALTER TABLE [Residents] DROP CONSTRAINT ' + @var14 + ';');
    ALTER TABLE [Residents] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Residents_BuildingId] ON [Residents] ([BuildingId]);
    CREATE INDEX [IX_Residents_BuildingId_ApartmentId] ON [Residents] ([BuildingId], [ApartmentId]);
    CREATE INDEX [IX_Residents_BuildingId_Phone] ON [Residents] ([BuildingId], [Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Residents_ApartmentId] ON [Residents];
    DROP INDEX [IX_Residents_BuildingId_ApartmentId] ON [Residents];
    DECLARE @var15 nvarchar(max);
    SELECT @var15 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Residents]') AND [c].[name] = N'ApartmentId');
    IF @var15 IS NOT NULL EXEC(N'ALTER TABLE [Residents] DROP CONSTRAINT ' + @var15 + ';');
    ALTER TABLE [Residents] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Residents_ApartmentId] ON [Residents] ([ApartmentId]);
    CREATE INDEX [IX_Residents_BuildingId_ApartmentId] ON [Residents] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var16 nvarchar(max);
    SELECT @var16 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Residents]') AND [c].[name] = N'Id');
    IF @var16 IS NOT NULL EXEC(N'ALTER TABLE [Residents] DROP CONSTRAINT ' + @var16 + ';');
    ALTER TABLE [Residents] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_QrTokens_BuildingId_ApartmentId] ON [QrTokens];
    DECLARE @var17 nvarchar(max);
    SELECT @var17 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[QrTokens]') AND [c].[name] = N'BuildingId');
    IF @var17 IS NOT NULL EXEC(N'ALTER TABLE [QrTokens] DROP CONSTRAINT ' + @var17 + ';');
    ALTER TABLE [QrTokens] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_QrTokens_BuildingId_ApartmentId] ON [QrTokens] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_QrTokens_BuildingId_ApartmentId] ON [QrTokens];
    DECLARE @var18 nvarchar(max);
    SELECT @var18 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[QrTokens]') AND [c].[name] = N'ApartmentId');
    IF @var18 IS NOT NULL EXEC(N'ALTER TABLE [QrTokens] DROP CONSTRAINT ' + @var18 + ';');
    ALTER TABLE [QrTokens] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_QrTokens_BuildingId_ApartmentId] ON [QrTokens] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var19 nvarchar(max);
    SELECT @var19 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[QrTokens]') AND [c].[name] = N'Uid');
    IF @var19 IS NOT NULL EXEC(N'ALTER TABLE [QrTokens] DROP CONSTRAINT ' + @var19 + ';');
    ALTER TABLE [QrTokens] ALTER COLUMN [Uid] nvarchar(128) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var20 nvarchar(max);
    SELECT @var20 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Presence]') AND [c].[name] = N'BuildingId');
    IF @var20 IS NOT NULL EXEC(N'ALTER TABLE [Presence] DROP CONSTRAINT ' + @var20 + ';');
    ALTER TABLE [Presence] ALTER COLUMN [BuildingId] nvarchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var21 nvarchar(max);
    SELECT @var21 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Presence]') AND [c].[name] = N'ApartmentId');
    IF @var21 IS NOT NULL EXEC(N'ALTER TABLE [Presence] DROP CONSTRAINT ' + @var21 + ';');
    ALTER TABLE [Presence] ALTER COLUMN [ApartmentId] nvarchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var22 nvarchar(max);
    SELECT @var22 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Presence]') AND [c].[name] = N'Uid');
    IF @var22 IS NOT NULL EXEC(N'ALTER TABLE [Presence] DROP CONSTRAINT ' + @var22 + ';');
    ALTER TABLE [Presence] ALTER COLUMN [Uid] nvarchar(128) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes];
    DECLARE @var23 nvarchar(max);
    SELECT @var23 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollVotes]') AND [c].[name] = N'OptionId');
    IF @var23 IS NOT NULL EXEC(N'ALTER TABLE [PollVotes] DROP CONSTRAINT ' + @var23 + ';');
    ALTER TABLE [PollVotes] ALTER COLUMN [OptionId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes] ([BuildingId], [PollId], [OptionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_PollVotes_BuildingId_ApartmentId] ON [PollVotes];
    DECLARE @var24 nvarchar(max);
    SELECT @var24 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollVotes]') AND [c].[name] = N'ApartmentId');
    IF @var24 IS NOT NULL EXEC(N'ALTER TABLE [PollVotes] DROP CONSTRAINT ' + @var24 + ';');
    ALTER TABLE [PollVotes] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_PollVotes_BuildingId_ApartmentId] ON [PollVotes] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes];
    DECLARE @var25 nvarchar(max);
    SELECT @var25 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollVotes]') AND [c].[name] = N'PollId');
    IF @var25 IS NOT NULL EXEC(N'ALTER TABLE [PollVotes] DROP CONSTRAINT ' + @var25 + ';');
    ALTER TABLE [PollVotes] ALTER COLUMN [PollId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes] ([BuildingId], [PollId], [OptionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_PollVotes_BuildingId_ApartmentId] ON [PollVotes];
    DROP INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes];
    DECLARE @var26 nvarchar(max);
    SELECT @var26 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollVotes]') AND [c].[name] = N'BuildingId');
    IF @var26 IS NOT NULL EXEC(N'ALTER TABLE [PollVotes] DROP CONSTRAINT ' + @var26 + ';');
    ALTER TABLE [PollVotes] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_PollVotes_BuildingId_ApartmentId] ON [PollVotes] ([BuildingId], [ApartmentId]);
    CREATE INDEX [IX_PollVotes_BuildingId_PollId_OptionId] ON [PollVotes] ([BuildingId], [PollId], [OptionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var27 nvarchar(max);
    SELECT @var27 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Polls]') AND [c].[name] = N'Id');
    IF @var27 IS NOT NULL EXEC(N'ALTER TABLE [Polls] DROP CONSTRAINT ' + @var27 + ';');
    ALTER TABLE [Polls] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var28 nvarchar(max);
    SELECT @var28 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Polls]') AND [c].[name] = N'BuildingId');
    IF @var28 IS NOT NULL EXEC(N'ALTER TABLE [Polls] DROP CONSTRAINT ' + @var28 + ';');
    ALTER TABLE [Polls] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var29 nvarchar(max);
    SELECT @var29 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollOptions]') AND [c].[name] = N'Id');
    IF @var29 IS NOT NULL EXEC(N'ALTER TABLE [PollOptions] DROP CONSTRAINT ' + @var29 + ';');
    ALTER TABLE [PollOptions] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var30 nvarchar(max);
    SELECT @var30 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollOptions]') AND [c].[name] = N'PollId');
    IF @var30 IS NOT NULL EXEC(N'ALTER TABLE [PollOptions] DROP CONSTRAINT ' + @var30 + ';');
    ALTER TABLE [PollOptions] ALTER COLUMN [PollId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var31 nvarchar(max);
    SELECT @var31 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PollOptions]') AND [c].[name] = N'BuildingId');
    IF @var31 IS NOT NULL EXEC(N'ALTER TABLE [PollOptions] DROP CONSTRAINT ' + @var31 + ';');
    ALTER TABLE [PollOptions] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Notifications_BuildingId_RecipientApartmentId] ON [Notifications];
    DECLARE @var32 nvarchar(max);
    SELECT @var32 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Notifications]') AND [c].[name] = N'RecipientApartmentId');
    IF @var32 IS NOT NULL EXEC(N'ALTER TABLE [Notifications] DROP CONSTRAINT ' + @var32 + ';');
    ALTER TABLE [Notifications] ALTER COLUMN [RecipientApartmentId] nvarchar(64) NULL;
    CREATE INDEX [IX_Notifications_BuildingId_RecipientApartmentId] ON [Notifications] ([BuildingId], [RecipientApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var33 nvarchar(max);
    SELECT @var33 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Notifications]') AND [c].[name] = N'Id');
    IF @var33 IS NOT NULL EXEC(N'ALTER TABLE [Notifications] DROP CONSTRAINT ' + @var33 + ';');
    ALTER TABLE [Notifications] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Notifications_BuildingId_RecipientApartmentId] ON [Notifications];
    DECLARE @var34 nvarchar(max);
    SELECT @var34 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Notifications]') AND [c].[name] = N'BuildingId');
    IF @var34 IS NOT NULL EXEC(N'ALTER TABLE [Notifications] DROP CONSTRAINT ' + @var34 + ';');
    ALTER TABLE [Notifications] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Notifications_BuildingId_RecipientApartmentId] ON [Notifications] ([BuildingId], [RecipientApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_MonthlyApartmentShares_BuildingId_ApartmentId] ON [MonthlyApartmentShares];
    DECLARE @var35 nvarchar(max);
    SELECT @var35 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[MonthlyApartmentShares]') AND [c].[name] = N'ApartmentId');
    IF @var35 IS NOT NULL EXEC(N'ALTER TABLE [MonthlyApartmentShares] DROP CONSTRAINT ' + @var35 + ';');
    ALTER TABLE [MonthlyApartmentShares] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_MonthlyApartmentShares_BuildingId_ApartmentId] ON [MonthlyApartmentShares] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var36 nvarchar(max);
    SELECT @var36 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[MonthlyApartmentShares]') AND [c].[name] = N'MonthKey');
    IF @var36 IS NOT NULL EXEC(N'ALTER TABLE [MonthlyApartmentShares] DROP CONSTRAINT ' + @var36 + ';');
    ALTER TABLE [MonthlyApartmentShares] ALTER COLUMN [MonthKey] char(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_MonthlyApartmentShares_BuildingId_ApartmentId] ON [MonthlyApartmentShares];
    DECLARE @var37 nvarchar(max);
    SELECT @var37 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[MonthlyApartmentShares]') AND [c].[name] = N'BuildingId');
    IF @var37 IS NOT NULL EXEC(N'ALTER TABLE [MonthlyApartmentShares] DROP CONSTRAINT ' + @var37 + ';');
    ALTER TABLE [MonthlyApartmentShares] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_MonthlyApartmentShares_BuildingId_ApartmentId] ON [MonthlyApartmentShares] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var38 nvarchar(max);
    SELECT @var38 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[MaintenanceRecords]') AND [c].[name] = N'Id');
    IF @var38 IS NOT NULL EXEC(N'ALTER TABLE [MaintenanceRecords] DROP CONSTRAINT ' + @var38 + ';');
    ALTER TABLE [MaintenanceRecords] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var39 nvarchar(max);
    SELECT @var39 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[MaintenanceRecords]') AND [c].[name] = N'BuildingId');
    IF @var39 IS NOT NULL EXEC(N'ALTER TABLE [MaintenanceRecords] DROP CONSTRAINT ' + @var39 + ';');
    ALTER TABLE [MaintenanceRecords] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var40 nvarchar(max);
    SELECT @var40 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[GlobalSettings]') AND [c].[name] = N'Id');
    IF @var40 IS NOT NULL EXEC(N'ALTER TABLE [GlobalSettings] DROP CONSTRAINT ' + @var40 + ';');
    ALTER TABLE [GlobalSettings] ALTER COLUMN [Id] nvarchar(20) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var41 nvarchar(max);
    SELECT @var41 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Floors]') AND [c].[name] = N'Id');
    IF @var41 IS NOT NULL EXEC(N'ALTER TABLE [Floors] DROP CONSTRAINT ' + @var41 + ';');
    ALTER TABLE [Floors] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var42 nvarchar(max);
    SELECT @var42 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Floors]') AND [c].[name] = N'BuildingId');
    IF @var42 IS NOT NULL EXEC(N'ALTER TABLE [Floors] DROP CONSTRAINT ' + @var42 + ';');
    ALTER TABLE [Floors] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var43 nvarchar(max);
    SELECT @var43 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[FinancialCategories]') AND [c].[name] = N'Id');
    IF @var43 IS NOT NULL EXEC(N'ALTER TABLE [FinancialCategories] DROP CONSTRAINT ' + @var43 + ';');
    ALTER TABLE [FinancialCategories] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var44 nvarchar(max);
    SELECT @var44 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[FinancialCategories]') AND [c].[name] = N'Kind');
    IF @var44 IS NOT NULL EXEC(N'ALTER TABLE [FinancialCategories] DROP CONSTRAINT ' + @var44 + ';');
    ALTER TABLE [FinancialCategories] ALTER COLUMN [Kind] nvarchar(10) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var45 nvarchar(max);
    SELECT @var45 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[FinancialCategories]') AND [c].[name] = N'BuildingId');
    IF @var45 IS NOT NULL EXEC(N'ALTER TABLE [FinancialCategories] DROP CONSTRAINT ' + @var45 + ';');
    ALTER TABLE [FinancialCategories] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var46 nvarchar(max);
    SELECT @var46 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Expenses]') AND [c].[name] = N'MonthKey');
    IF @var46 IS NOT NULL EXEC(N'ALTER TABLE [Expenses] DROP CONSTRAINT ' + @var46 + ';');
    ALTER TABLE [Expenses] ALTER COLUMN [MonthKey] char(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses];
    DECLARE @var47 nvarchar(max);
    SELECT @var47 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Expenses]') AND [c].[name] = N'CategoryKind');
    IF @var47 IS NOT NULL EXEC(N'ALTER TABLE [Expenses] DROP CONSTRAINT ' + @var47 + ';');
    ALTER TABLE [Expenses] ALTER COLUMN [CategoryKind] nvarchar(10) NOT NULL;
    CREATE INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses];
    DECLARE @var48 nvarchar(max);
    SELECT @var48 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Expenses]') AND [c].[name] = N'CategoryId');
    IF @var48 IS NOT NULL EXEC(N'ALTER TABLE [Expenses] DROP CONSTRAINT ' + @var48 + ';');
    ALTER TABLE [Expenses] ALTER COLUMN [CategoryId] nvarchar(64) NULL;
    CREATE INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var49 nvarchar(max);
    SELECT @var49 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Expenses]') AND [c].[name] = N'Id');
    IF @var49 IS NOT NULL EXEC(N'ALTER TABLE [Expenses] DROP CONSTRAINT ' + @var49 + ';');
    ALTER TABLE [Expenses] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses];
    DECLARE @var50 nvarchar(max);
    SELECT @var50 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Expenses]') AND [c].[name] = N'BuildingId');
    IF @var50 IS NOT NULL EXEC(N'ALTER TABLE [Expenses] DROP CONSTRAINT ' + @var50 + ';');
    ALTER TABLE [Expenses] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Expenses_BuildingId_CategoryKind_CategoryId] ON [Expenses] ([BuildingId], [CategoryKind], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Dvrs_BuildingId] ON [Dvrs];
    DECLARE @var51 nvarchar(max);
    SELECT @var51 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dvrs]') AND [c].[name] = N'BuildingId');
    IF @var51 IS NOT NULL EXEC(N'ALTER TABLE [Dvrs] DROP CONSTRAINT ' + @var51 + ';');
    ALTER TABLE [Dvrs] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Dvrs_BuildingId] ON [Dvrs] ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var52 nvarchar(max);
    SELECT @var52 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dvrs]') AND [c].[name] = N'Id');
    IF @var52 IS NOT NULL EXEC(N'ALTER TABLE [Dvrs] DROP CONSTRAINT ' + @var52 + ';');
    ALTER TABLE [Dvrs] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var53 nvarchar(max);
    SELECT @var53 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Deposits]') AND [c].[name] = N'MonthKey');
    IF @var53 IS NOT NULL EXEC(N'ALTER TABLE [Deposits] DROP CONSTRAINT ' + @var53 + ';');
    ALTER TABLE [Deposits] ALTER COLUMN [MonthKey] char(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Deposits_BuildingId_ApartmentId] ON [Deposits];
    DECLARE @var54 nvarchar(max);
    SELECT @var54 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Deposits]') AND [c].[name] = N'ApartmentId');
    IF @var54 IS NOT NULL EXEC(N'ALTER TABLE [Deposits] DROP CONSTRAINT ' + @var54 + ';');
    ALTER TABLE [Deposits] ALTER COLUMN [ApartmentId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Deposits_BuildingId_ApartmentId] ON [Deposits] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var55 nvarchar(max);
    SELECT @var55 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Deposits]') AND [c].[name] = N'Id');
    IF @var55 IS NOT NULL EXEC(N'ALTER TABLE [Deposits] DROP CONSTRAINT ' + @var55 + ';');
    ALTER TABLE [Deposits] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Deposits_BuildingId_ApartmentId] ON [Deposits];
    DECLARE @var56 nvarchar(max);
    SELECT @var56 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Deposits]') AND [c].[name] = N'BuildingId');
    IF @var56 IS NOT NULL EXEC(N'ALTER TABLE [Deposits] DROP CONSTRAINT ' + @var56 + ';');
    ALTER TABLE [Deposits] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Deposits_BuildingId_ApartmentId] ON [Deposits] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_DepositEditHistory_BuildingId_DepositId] ON [DepositEditHistory];
    DECLARE @var57 nvarchar(max);
    SELECT @var57 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DepositEditHistory]') AND [c].[name] = N'DepositId');
    IF @var57 IS NOT NULL EXEC(N'ALTER TABLE [DepositEditHistory] DROP CONSTRAINT ' + @var57 + ';');
    ALTER TABLE [DepositEditHistory] ALTER COLUMN [DepositId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_DepositEditHistory_BuildingId_DepositId] ON [DepositEditHistory] ([BuildingId], [DepositId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_DepositEditHistory_BuildingId_DepositId] ON [DepositEditHistory];
    DECLARE @var58 nvarchar(max);
    SELECT @var58 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DepositEditHistory]') AND [c].[name] = N'BuildingId');
    IF @var58 IS NOT NULL EXEC(N'ALTER TABLE [DepositEditHistory] DROP CONSTRAINT ' + @var58 + ';');
    ALTER TABLE [DepositEditHistory] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_DepositEditHistory_BuildingId_DepositId] ON [DepositEditHistory] ([BuildingId], [DepositId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Cameras_DvrId_Channel] ON [Cameras];
    DECLARE @var59 nvarchar(max);
    SELECT @var59 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Cameras]') AND [c].[name] = N'DvrId');
    IF @var59 IS NOT NULL EXEC(N'ALTER TABLE [Cameras] DROP CONSTRAINT ' + @var59 + ';');
    ALTER TABLE [Cameras] ALTER COLUMN [DvrId] nvarchar(64) NOT NULL;
    CREATE UNIQUE INDEX [IX_Cameras_DvrId_Channel] ON [Cameras] ([DvrId], [Channel]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Cameras_BuildingId] ON [Cameras];
    DECLARE @var60 nvarchar(max);
    SELECT @var60 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Cameras]') AND [c].[name] = N'BuildingId');
    IF @var60 IS NOT NULL EXEC(N'ALTER TABLE [Cameras] DROP CONSTRAINT ' + @var60 + ';');
    ALTER TABLE [Cameras] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Cameras_BuildingId] ON [Cameras] ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var61 nvarchar(max);
    SELECT @var61 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Cameras]') AND [c].[name] = N'Id');
    IF @var61 IS NOT NULL EXEC(N'ALTER TABLE [Cameras] DROP CONSTRAINT ' + @var61 + ';');
    ALTER TABLE [Cameras] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var62 nvarchar(max);
    SELECT @var62 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[BuildingSettings]') AND [c].[name] = N'BuildingId');
    IF @var62 IS NOT NULL EXEC(N'ALTER TABLE [BuildingSettings] DROP CONSTRAINT ' + @var62 + ';');
    ALTER TABLE [BuildingSettings] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var63 nvarchar(max);
    SELECT @var63 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Buildings]') AND [c].[name] = N'Id');
    IF @var63 IS NOT NULL EXEC(N'ALTER TABLE [Buildings] DROP CONSTRAINT ' + @var63 + ';');
    ALTER TABLE [Buildings] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_BuildingAdmins_AdminUid] ON [BuildingAdmins];
    DECLARE @var64 nvarchar(max);
    SELECT @var64 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[BuildingAdmins]') AND [c].[name] = N'AdminUid');
    IF @var64 IS NOT NULL EXEC(N'ALTER TABLE [BuildingAdmins] DROP CONSTRAINT ' + @var64 + ';');
    ALTER TABLE [BuildingAdmins] ALTER COLUMN [AdminUid] nvarchar(128) NOT NULL;
    CREATE INDEX [IX_BuildingAdmins_AdminUid] ON [BuildingAdmins] ([AdminUid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var65 nvarchar(max);
    SELECT @var65 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[BuildingAdmins]') AND [c].[name] = N'BuildingId');
    IF @var65 IS NOT NULL EXEC(N'ALTER TABLE [BuildingAdmins] DROP CONSTRAINT ' + @var65 + ';');
    ALTER TABLE [BuildingAdmins] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var66 nvarchar(max);
    SELECT @var66 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[BackupHistory]') AND [c].[name] = N'Id');
    IF @var66 IS NOT NULL EXEC(N'ALTER TABLE [BackupHistory] DROP CONSTRAINT ' + @var66 + ';');
    ALTER TABLE [BackupHistory] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var67 nvarchar(max);
    SELECT @var67 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AuditLog]') AND [c].[name] = N'MonthKey');
    IF @var67 IS NOT NULL EXEC(N'ALTER TABLE [AuditLog] DROP CONSTRAINT ' + @var67 + ';');
    ALTER TABLE [AuditLog] ALTER COLUMN [MonthKey] nvarchar(7) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_AuditLog_BuildingId_Ts] ON [AuditLog];
    DECLARE @var68 nvarchar(max);
    SELECT @var68 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AuditLog]') AND [c].[name] = N'BuildingId');
    IF @var68 IS NOT NULL EXEC(N'ALTER TABLE [AuditLog] DROP CONSTRAINT ' + @var68 + ';');
    ALTER TABLE [AuditLog] ALTER COLUMN [BuildingId] nvarchar(64) NULL;
    CREATE INDEX [IX_AuditLog_BuildingId_Ts] ON [AuditLog] ([BuildingId], [Ts]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Apartments_BuildingId_FloorId] ON [Apartments];
    DECLARE @var69 nvarchar(max);
    SELECT @var69 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Apartments]') AND [c].[name] = N'FloorId');
    IF @var69 IS NOT NULL EXEC(N'ALTER TABLE [Apartments] DROP CONSTRAINT ' + @var69 + ';');
    ALTER TABLE [Apartments] ALTER COLUMN [FloorId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Apartments_BuildingId_FloorId] ON [Apartments] ([BuildingId], [FloorId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DECLARE @var70 nvarchar(max);
    SELECT @var70 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Apartments]') AND [c].[name] = N'Id');
    IF @var70 IS NOT NULL EXEC(N'ALTER TABLE [Apartments] DROP CONSTRAINT ' + @var70 + ';');
    ALTER TABLE [Apartments] ALTER COLUMN [Id] nvarchar(64) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    DROP INDEX [IX_Apartments_BuildingId_FloorId] ON [Apartments];
    DROP INDEX [IX_Apartments_BuildingId_Number] ON [Apartments];
    DECLARE @var71 nvarchar(max);
    SELECT @var71 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Apartments]') AND [c].[name] = N'BuildingId');
    IF @var71 IS NOT NULL EXEC(N'ALTER TABLE [Apartments] DROP CONSTRAINT ' + @var71 + ';');
    ALTER TABLE [Apartments] ALTER COLUMN [BuildingId] nvarchar(64) NOT NULL;
    CREATE INDEX [IX_Apartments_BuildingId_FloorId] ON [Apartments] ([BuildingId], [FloorId]);
    CREATE UNIQUE INDEX [IX_Apartments_BuildingId_Number] ON [Apartments] ([BuildingId], [Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Apartments] ADD CONSTRAINT [PK_Apartments] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BackupHistory] ADD CONSTRAINT [PK_BackupHistory] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BuildingAdmins] ADD CONSTRAINT [PK_BuildingAdmins] PRIMARY KEY ([BuildingId], [AdminUid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Buildings] ADD CONSTRAINT [PK_Buildings] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BuildingSettings] ADD CONSTRAINT [PK_BuildingSettings] PRIMARY KEY ([BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Cameras] ADD CONSTRAINT [PK_Cameras] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Deposits] ADD CONSTRAINT [PK_Deposits] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Dvrs] ADD CONSTRAINT [PK_Dvrs] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Expenses] ADD CONSTRAINT [PK_Expenses] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [FinancialCategories] ADD CONSTRAINT [PK_FinancialCategories] PRIMARY KEY ([BuildingId], [Kind], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Floors] ADD CONSTRAINT [PK_Floors] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [GlobalSettings] ADD CONSTRAINT [PK_GlobalSettings] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [MaintenanceRecords] ADD CONSTRAINT [PK_MaintenanceRecords] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [MonthlyApartmentShares] ADD CONSTRAINT [PK_MonthlyApartmentShares] PRIMARY KEY ([BuildingId], [MonthKey], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Notifications] ADD CONSTRAINT [PK_Notifications] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [PollOptions] ADD CONSTRAINT [PK_PollOptions] PRIMARY KEY ([BuildingId], [PollId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Polls] ADD CONSTRAINT [PK_Polls] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [PollVotes] ADD CONSTRAINT [PK_PollVotes] PRIMARY KEY ([BuildingId], [PollId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Presence] ADD CONSTRAINT [PK_Presence] PRIMARY KEY ([Uid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [QrTokens] ADD CONSTRAINT [PK_QrTokens] PRIMARY KEY ([Uid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Residents] ADD CONSTRAINT [PK_Residents] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Revenues] ADD CONSTRAINT [PK_Revenues] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [ScheduledBackupSettings] ADD CONSTRAINT [PK_ScheduledBackupSettings] PRIMARY KEY ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [UserPermissions] ADD CONSTRAINT [PK_UserPermissions] PRIMARY KEY ([Uid], [Permission]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Users] ADD CONSTRAINT [PK_Users] PRIMARY KEY ([Uid]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [WalletAdjustments] ADD CONSTRAINT [PK_WalletAdjustments] PRIMARY KEY ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Apartments] ADD CONSTRAINT [FK_Apartments_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Apartments] ADD CONSTRAINT [FK_Apartments_Floors_BuildingId_FloorId] FOREIGN KEY ([BuildingId], [FloorId]) REFERENCES [Floors] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [AuditLog] ADD CONSTRAINT [FK_AuditLog_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE SET NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BuildingAdmins] ADD CONSTRAINT [FK_BuildingAdmins_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BuildingAdmins] ADD CONSTRAINT [FK_BuildingAdmins_Users_AdminUid] FOREIGN KEY ([AdminUid]) REFERENCES [Users] ([Uid]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [BuildingSettings] ADD CONSTRAINT [FK_BuildingSettings_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Cameras] ADD CONSTRAINT [FK_Cameras_Dvrs_DvrId] FOREIGN KEY ([DvrId]) REFERENCES [Dvrs] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [DepositEditHistory] ADD CONSTRAINT [FK_DepositEditHistory_Deposits_BuildingId_DepositId] FOREIGN KEY ([BuildingId], [DepositId]) REFERENCES [Deposits] ([BuildingId], [Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Deposits] ADD CONSTRAINT [FK_Deposits_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Deposits] ADD CONSTRAINT [FK_Deposits_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Dvrs] ADD CONSTRAINT [FK_Dvrs_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Expenses] ADD CONSTRAINT [FK_Expenses_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Expenses] ADD CONSTRAINT [FK_Expenses_FinancialCategories_BuildingId_CategoryKind_CategoryId] FOREIGN KEY ([BuildingId], [CategoryKind], [CategoryId]) REFERENCES [FinancialCategories] ([BuildingId], [Kind], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [FinancialCategories] ADD CONSTRAINT [FK_FinancialCategories_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Floors] ADD CONSTRAINT [FK_Floors_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [MaintenanceRecords] ADD CONSTRAINT [FK_MaintenanceRecords_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [MonthlyApartmentShares] ADD CONSTRAINT [FK_MonthlyApartmentShares_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [MonthlyApartmentShares] ADD CONSTRAINT [FK_MonthlyApartmentShares_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Notifications] ADD CONSTRAINT [FK_Notifications_Apartments_BuildingId_RecipientApartmentId] FOREIGN KEY ([BuildingId], [RecipientApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Notifications] ADD CONSTRAINT [FK_Notifications_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [PollOptions] ADD CONSTRAINT [FK_PollOptions_Polls_BuildingId_PollId] FOREIGN KEY ([BuildingId], [PollId]) REFERENCES [Polls] ([BuildingId], [Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Polls] ADD CONSTRAINT [FK_Polls_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [PollVotes] ADD CONSTRAINT [FK_PollVotes_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [PollVotes] ADD CONSTRAINT [FK_PollVotes_PollOptions_BuildingId_PollId_OptionId] FOREIGN KEY ([BuildingId], [PollId], [OptionId]) REFERENCES [PollOptions] ([BuildingId], [PollId], [Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [QrTokens] ADD CONSTRAINT [FK_QrTokens_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [QrTokens] ADD CONSTRAINT [FK_QrTokens_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Residents] ADD CONSTRAINT [FK_Residents_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Revenues] ADD CONSTRAINT [FK_Revenues_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [Revenues] ADD CONSTRAINT [FK_Revenues_FinancialCategories_BuildingId_CategoryKind_CategoryId] FOREIGN KEY ([BuildingId], [CategoryKind], [CategoryId]) REFERENCES [FinancialCategories] ([BuildingId], [Kind], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [UserPermissions] ADD CONSTRAINT [FK_UserPermissions_Users_Uid] FOREIGN KEY ([Uid]) REFERENCES [Users] ([Uid]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [WalletAdjustments] ADD CONSTRAINT [FK_WalletAdjustments_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    ALTER TABLE [WalletAdjustments] ADD CONSTRAINT [FK_WalletAdjustments_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117012657_Phase04_StandardizeKeyColumnTypes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261117012657_Phase04_StandardizeKeyColumnTypes', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117050000_Phase05_RemoveRedundantResidentIndexes'
)
BEGIN
    IF OBJECT_ID(N'dbo.Residents', N'U') IS NOT NULL
    BEGIN
        IF EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_Residents_ApartmentId'
              AND object_id = OBJECT_ID(N'dbo.Residents')
        )
            DROP INDEX [IX_Residents_ApartmentId] ON [dbo].[Residents];

        IF EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_Residents_BuildingId'
              AND object_id = OBJECT_ID(N'dbo.Residents')
        )
            DROP INDEX [IX_Residents_BuildingId] ON [dbo].[Residents];
    END;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117050000_Phase05_RemoveRedundantResidentIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261117050000_Phase05_RemoveRedundantResidentIndexes', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130000_AddUserTwoFactor'
)
BEGIN
    ALTER TABLE [Users] ADD [TwoFactorEnabled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130000_AddUserTwoFactor'
)
BEGIN
    ALTER TABLE [Users] ADD [TwoFactorSecretEncrypted] nvarchar(512) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130000_AddUserTwoFactor'
)
BEGIN
    ALTER TABLE [Users] ADD [TwoFactorRecoveryCodesJson] nvarchar(4000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130000_AddUserTwoFactor'
)
BEGIN
    ALTER TABLE [Users] ADD [TwoFactorLastUsedStep] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130000_AddUserTwoFactor'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261117130000_AddUserTwoFactor', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [Persons] (
        [PersonId] uniqueidentifier NOT NULL,
        [LegalName] nvarchar(200) NULL,
        [DisplayName] nvarchar(160) NOT NULL,
        [PrimaryEmail] nvarchar(254) NULL,
        [PrimaryPhone] nvarchar(32) NULL,
        [Whatsapp] nvarchar(32) NULL,
        [PhotoUrl] nvarchar(2048) NULL,
        [IsArchived] bit NOT NULL,
        [ArchivedAtUtc] datetime2(3) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Persons] PRIMARY KEY ([PersonId]),
        CONSTRAINT [CK_Persons_ArchiveState] CHECK ((([IsArchived] = 0 AND [ArchivedAtUtc] IS NULL) OR ([IsArchived] = 1 AND [ArchivedAtUtc] IS NOT NULL)))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [RoleDefinitions] (
        [RoleKey] nvarchar(64) NOT NULL,
        [DisplayName] nvarchar(120) NOT NULL,
        [IsSystemRole] bit NOT NULL DEFAULT CAST(0 AS bit),
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_RoleDefinitions] PRIMARY KEY ([RoleKey])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [UserAccounts] (
        [AccountId] uniqueidentifier NOT NULL,
        [PersonId] uniqueidentifier NOT NULL,
        [AccountStatus] tinyint NOT NULL,
        [NormalizedEmail] nvarchar(254) NULL,
        [ExternalProvider] nvarchar(40) NULL,
        [ExternalSubject] nvarchar(200) NULL,
        [SecurityStamp] nvarchar(128) NOT NULL,
        [LastLoginAtUtc] datetime2(3) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_UserAccounts] PRIMARY KEY ([AccountId]),
        CONSTRAINT [UQ_UserAccounts_PersonId] UNIQUE ([PersonId]),
        CONSTRAINT [CK_UserAccounts_AccountStatus] CHECK ([AccountStatus] IN (0,1,2,3)),
        CONSTRAINT [CK_UserAccounts_ExternalLoginPair] CHECK ((([ExternalProvider] IS NULL AND [ExternalSubject] IS NULL) OR ([ExternalProvider] IS NOT NULL AND [ExternalSubject] IS NOT NULL))),
        CONSTRAINT [FK_UserAccounts_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [RolePermissions] (
        [RoleKey] nvarchar(64) NOT NULL,
        [PermissionKey] nvarchar(100) NOT NULL,
        [Effect] tinyint NOT NULL,
        CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleKey], [PermissionKey]),
        CONSTRAINT [CK_RolePermissions_Effect] CHECK ([Effect] IN (0,1)),
        CONSTRAINT [FK_RolePermissions_RoleDefinitions_RoleKey] FOREIGN KEY ([RoleKey]) REFERENCES [RoleDefinitions] ([RoleKey])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [AccountPermissionOverrides] (
        [OverrideId] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [PermissionKey] nvarchar(100) NOT NULL,
        [Effect] tinyint NOT NULL,
        [ScopeType] tinyint NOT NULL,
        [ScopeBuildingId] nvarchar(64) NULL,
        [ScopeApartmentId] nvarchar(64) NULL,
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidToUtc] datetime2(3) NULL,
        [GrantedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [GrantedByAccountId] uniqueidentifier NULL,
        [GrantReason] nvarchar(500) NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [RevokedByAccountId] uniqueidentifier NULL,
        [RevocationReason] nvarchar(500) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_AccountPermissionOverrides] PRIMARY KEY ([OverrideId]),
        CONSTRAINT [CK_AccountPermissionOverrides_Effect] CHECK ([Effect] IN (0,1)),
        CONSTRAINT [CK_AccountPermissionOverrides_Revocation] CHECK ((([RevokedAtUtc] IS NULL AND [RevokedByAccountId] IS NULL AND [RevocationReason] IS NULL) OR ([RevokedAtUtc] IS NOT NULL AND [RevokedByAccountId] IS NOT NULL))),
        CONSTRAINT [CK_AccountPermissionOverrides_Scope] CHECK ((([ScopeType] IN (0,3) AND [ScopeBuildingId] IS NULL AND [ScopeApartmentId] IS NULL) OR ([ScopeType] = 1 AND [ScopeBuildingId] IS NOT NULL AND [ScopeApartmentId] IS NULL) OR ([ScopeType] = 2 AND [ScopeBuildingId] IS NOT NULL AND [ScopeApartmentId] IS NOT NULL))),
        CONSTRAINT [CK_AccountPermissionOverrides_Validity] CHECK ([ValidToUtc] IS NULL OR [ValidToUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_AccountPermissionOverrides_Apartments_ScopeBuildingId_ScopeApartmentId] FOREIGN KEY ([ScopeBuildingId], [ScopeApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_AccountPermissionOverrides_Buildings_ScopeBuildingId] FOREIGN KEY ([ScopeBuildingId]) REFERENCES [Buildings] ([Id]),
        CONSTRAINT [FK_AccountPermissionOverrides_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_AccountPermissionOverrides_UserAccounts_GrantedByAccountId] FOREIGN KEY ([GrantedByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_AccountPermissionOverrides_UserAccounts_RevokedByAccountId] FOREIGN KEY ([RevokedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [ApartmentAccessGrants] (
        [GrantId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [PersonId] uniqueidentifier NOT NULL,
        [GrantType] tinyint NOT NULL,
        [PermissionSetKey] nvarchar(80) NOT NULL,
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidToUtc] datetime2(3) NULL,
        [GrantedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [GrantedByAccountId] uniqueidentifier NOT NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [RevokedByAccountId] uniqueidentifier NULL,
        [Reason] nvarchar(500) NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ApartmentAccessGrants] PRIMARY KEY ([GrantId]),
        CONSTRAINT [CK_ApartmentAccessGrants_BoundedUrgentAccess] CHECK (([GrantType] NOT IN (4,5) OR [ValidToUtc] IS NOT NULL)),
        CONSTRAINT [CK_ApartmentAccessGrants_GrantType] CHECK ([GrantType] IN (1,2,3,4,5)),
        CONSTRAINT [CK_ApartmentAccessGrants_PermissionSet] CHECK ((([GrantType] = 1 AND [PermissionSetKey] = N'apartment.access.family.v1') OR ([GrantType] = 2 AND [PermissionSetKey] = N'apartment.access.tenant.v1') OR ([GrantType] = 3 AND [PermissionSetKey] = N'apartment.access.caretaker.v1') OR ([GrantType] = 4 AND [PermissionSetKey] = N'apartment.access.emergency.v1') OR ([GrantType] = 5 AND [PermissionSetKey] = N'apartment.access.temporary.v1'))),
        CONSTRAINT [CK_ApartmentAccessGrants_Reason] CHECK (LEN(LTRIM(RTRIM([Reason]))) > 0),
        CONSTRAINT [CK_ApartmentAccessGrants_Revocation] CHECK ((([RevokedAtUtc] IS NULL AND [RevokedByAccountId] IS NULL) OR ([RevokedAtUtc] IS NOT NULL AND [RevokedByAccountId] IS NOT NULL))),
        CONSTRAINT [CK_ApartmentAccessGrants_Validity] CHECK ([ValidToUtc] IS NULL OR [ValidToUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_ApartmentAccessGrants_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_ApartmentAccessGrants_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId]),
        CONSTRAINT [FK_ApartmentAccessGrants_UserAccounts_GrantedByAccountId] FOREIGN KEY ([GrantedByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_ApartmentAccessGrants_UserAccounts_RevokedByAccountId] FOREIGN KEY ([RevokedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [ApartmentOccupancies] (
        [OccupancyId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [PersonId] uniqueidentifier NOT NULL,
        [OccupancyType] tinyint NOT NULL,
        [IsPrimary] bit NOT NULL,
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidToUtc] datetime2(3) NULL,
        [RecordedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [RecordedByAccountId] uniqueidentifier NULL,
        [Notes] nvarchar(1000) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ApartmentOccupancies] PRIMARY KEY ([OccupancyId]),
        CONSTRAINT [CK_ApartmentOccupancies_Type] CHECK ([OccupancyType] IN (0,1,2,3)),
        CONSTRAINT [CK_ApartmentOccupancies_Validity] CHECK ([ValidToUtc] IS NULL OR [ValidToUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_ApartmentOccupancies_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_ApartmentOccupancies_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId]),
        CONSTRAINT [FK_ApartmentOccupancies_UserAccounts_RecordedByAccountId] FOREIGN KEY ([RecordedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [ApartmentOwnerships] (
        [OwnershipId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [PersonId] uniqueidentifier NOT NULL,
        [OwnershipSharePercent] decimal(9,6) NOT NULL,
        [CompletenessStatus] tinyint NOT NULL DEFAULT CAST(0 AS tinyint),
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidToUtc] datetime2(3) NULL,
        [RecordedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [RecordedByAccountId] uniqueidentifier NULL,
        [EvidenceReference] nvarchar(500) NOT NULL,
        [CompletenessVerifiedAtUtc] datetime2(3) NULL,
        [CompletenessVerifiedByAccountId] uniqueidentifier NULL,
        [Notes] nvarchar(1000) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ApartmentOwnerships] PRIMARY KEY ([OwnershipId]),
        CONSTRAINT [CK_ApartmentOwnerships_CompletenessStatus] CHECK ([CompletenessStatus] IN (0,1,2)),
        CONSTRAINT [CK_ApartmentOwnerships_CompletenessVerification] CHECK ((([CompletenessStatus] = 2 AND [CompletenessVerifiedAtUtc] IS NOT NULL AND [CompletenessVerifiedByAccountId] IS NOT NULL) OR ([CompletenessStatus] IN (0,1) AND [CompletenessVerifiedAtUtc] IS NULL AND [CompletenessVerifiedByAccountId] IS NULL))),
        CONSTRAINT [CK_ApartmentOwnerships_Evidence] CHECK (LEN(LTRIM(RTRIM([EvidenceReference]))) > 0),
        CONSTRAINT [CK_ApartmentOwnerships_Share] CHECK ([OwnershipSharePercent] > 0 AND [OwnershipSharePercent] <= 100),
        CONSTRAINT [CK_ApartmentOwnerships_Validity] CHECK ([ValidToUtc] IS NULL OR [ValidToUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_ApartmentOwnerships_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_ApartmentOwnerships_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId]),
        CONSTRAINT [FK_ApartmentOwnerships_UserAccounts_CompletenessVerifiedByAccountId] FOREIGN KEY ([CompletenessVerifiedByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_ApartmentOwnerships_UserAccounts_RecordedByAccountId] FOREIGN KEY ([RecordedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [LegacyIdentityMap] (
        [LegacyIdentityMapId] uniqueidentifier NOT NULL,
        [SourceSystem] nvarchar(80) NOT NULL,
        [SourceTable] nvarchar(128) NOT NULL,
        [SourceKey] nvarchar(256) NOT NULL,
        [PersonId] uniqueidentifier NULL,
        [AccountId] uniqueidentifier NULL,
        [MappingStatus] tinyint NOT NULL,
        [MatchMethod] nvarchar(80) NULL,
        [EvidenceReference] nvarchar(500) NULL,
        [ReviewReason] nvarchar(1000) NULL,
        [ReviewedAtUtc] datetime2(3) NULL,
        [ReviewedByAccountId] uniqueidentifier NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_LegacyIdentityMap] PRIMARY KEY ([LegacyIdentityMapId]),
        CONSTRAINT [UQ_LegacyIdentityMap_Source] UNIQUE ([SourceSystem], [SourceTable], [SourceKey]),
        CONSTRAINT [CK_LegacyIdentityMap_LinkTargets] CHECK ((([MappingStatus] IN (0,3,4) AND [PersonId] IS NULL AND [AccountId] IS NULL) OR ([MappingStatus] IN (1,2) AND [PersonId] IS NOT NULL))),
        CONSTRAINT [CK_LegacyIdentityMap_ResolvedReview] CHECK (([MappingStatus] NOT IN (1,2) OR ([ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL AND [ReviewReason] IS NOT NULL AND LEN(LTRIM(RTRIM([ReviewReason]))) > 0))),
        CONSTRAINT [CK_LegacyIdentityMap_ReviewStamp] CHECK ((([ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))),
        CONSTRAINT [CK_LegacyIdentityMap_SourceTable] CHECK ([SourceTable] IN (N'Users', N'Residents')),
        CONSTRAINT [CK_LegacyIdentityMap_Status] CHECK ([MappingStatus] IN (0,1,2,3,4)),
        CONSTRAINT [CK_LegacyIdentityMap_UserAccountTarget] CHECK ((([SourceTable] <> N'Users' OR [MappingStatus] NOT IN (1,2) OR [AccountId] IS NOT NULL) AND ([SourceTable] <> N'Residents' OR [AccountId] IS NULL))),
        CONSTRAINT [FK_LegacyIdentityMap_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId]),
        CONSTRAINT [FK_LegacyIdentityMap_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_LegacyIdentityMap_UserAccounts_ReviewedByAccountId] FOREIGN KEY ([ReviewedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [UserCredentials] (
        [CredentialId] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [CredentialType] tinyint NOT NULL,
        [CredentialHash] nvarchar(512) NOT NULL,
        [HashAlgorithm] nvarchar(40) NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ExpiresAtUtc] datetime2(3) NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [ReplacedByCredentialId] uniqueidentifier NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_UserCredentials] PRIMARY KEY ([CredentialId]),
        CONSTRAINT [UQ_UserCredentials_Credential_Account] UNIQUE ([CredentialId], [AccountId]),
        CONSTRAINT [CK_UserCredentials_Expiry] CHECK ([ExpiresAtUtc] IS NULL OR [ExpiresAtUtc] > [CreatedAtUtc]),
        CONSTRAINT [CK_UserCredentials_Type] CHECK ([CredentialType] IN (0,1)),
        CONSTRAINT [FK_UserCredentials_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_UserCredentials_UserCredentials_ReplacedByCredentialId_AccountId] FOREIGN KEY ([ReplacedByCredentialId], [AccountId]) REFERENCES [UserCredentials] ([CredentialId], [AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [UserRecoveryCodes] (
        [RecoveryCodeId] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [CodeHash] varbinary(64) NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UsedAtUtc] datetime2(3) NULL,
        CONSTRAINT [PK_UserRecoveryCodes] PRIMARY KEY ([RecoveryCodeId]),
        CONSTRAINT [FK_UserRecoveryCodes_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [UserRoleAssignments] (
        [RoleAssignmentId] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [RoleKey] nvarchar(64) NOT NULL,
        [ScopeType] tinyint NOT NULL,
        [ScopeBuildingId] nvarchar(64) NULL,
        [ScopeApartmentId] nvarchar(64) NULL,
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidToUtc] datetime2(3) NULL,
        [GrantedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [GrantedByAccountId] uniqueidentifier NULL,
        [GrantReason] nvarchar(500) NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [RevokedByAccountId] uniqueidentifier NULL,
        [RevocationReason] nvarchar(500) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_UserRoleAssignments] PRIMARY KEY ([RoleAssignmentId]),
        CONSTRAINT [CK_UserRoleAssignments_Revocation] CHECK ((([RevokedAtUtc] IS NULL AND [RevokedByAccountId] IS NULL AND [RevocationReason] IS NULL) OR ([RevokedAtUtc] IS NOT NULL AND [RevokedByAccountId] IS NOT NULL))),
        CONSTRAINT [CK_UserRoleAssignments_Scope] CHECK ((([ScopeType] IN (0,3) AND [ScopeBuildingId] IS NULL AND [ScopeApartmentId] IS NULL) OR ([ScopeType] = 1 AND [ScopeBuildingId] IS NOT NULL AND [ScopeApartmentId] IS NULL) OR ([ScopeType] = 2 AND [ScopeBuildingId] IS NOT NULL AND [ScopeApartmentId] IS NOT NULL))),
        CONSTRAINT [CK_UserRoleAssignments_Validity] CHECK ([ValidToUtc] IS NULL OR [ValidToUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_UserRoleAssignments_Apartments_ScopeBuildingId_ScopeApartmentId] FOREIGN KEY ([ScopeBuildingId], [ScopeApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_UserRoleAssignments_Buildings_ScopeBuildingId] FOREIGN KEY ([ScopeBuildingId]) REFERENCES [Buildings] ([Id]),
        CONSTRAINT [FK_UserRoleAssignments_RoleDefinitions_RoleKey] FOREIGN KEY ([RoleKey]) REFERENCES [RoleDefinitions] ([RoleKey]),
        CONSTRAINT [FK_UserRoleAssignments_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_UserRoleAssignments_UserAccounts_GrantedByAccountId] FOREIGN KEY ([GrantedByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_UserRoleAssignments_UserAccounts_RevokedByAccountId] FOREIGN KEY ([RevokedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE TABLE [UserTwoFactorSettings] (
        [AccountId] uniqueidentifier NOT NULL,
        [IsEnabled] bit NOT NULL,
        [SecretCiphertext] varbinary(max) NULL,
        [KeyVersion] nvarchar(64) NULL,
        [LastAcceptedTimeStep] bigint NULL,
        [EnrolledAtUtc] datetime2(3) NULL,
        [LastVerifiedAtUtc] datetime2(3) NULL,
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_UserTwoFactorSettings] PRIMARY KEY ([AccountId]),
        CONSTRAINT [CK_UserTwoFactorSettings_EnabledSecret] CHECK ((([IsEnabled] = 0 AND [SecretCiphertext] IS NULL AND [KeyVersion] IS NULL) OR ([IsEnabled] = 1 AND [SecretCiphertext] IS NOT NULL AND [KeyVersion] IS NOT NULL AND [EnrolledAtUtc] IS NOT NULL))),
        CONSTRAINT [FK_UserTwoFactorSettings_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_AccountPermissionOverrides_Account_Permission_Scope] ON [AccountPermissionOverrides] ([AccountId], [PermissionKey], [ScopeType], [ScopeBuildingId], [ScopeApartmentId], [ValidFromUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_AccountPermissionOverrides_GrantedByAccountId] ON [AccountPermissionOverrides] ([GrantedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_AccountPermissionOverrides_Permission_Scope] ON [AccountPermissionOverrides] ([PermissionKey], [ScopeType], [ScopeBuildingId], [ScopeApartmentId], [ValidFromUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_AccountPermissionOverrides_RevokedByAccountId] ON [AccountPermissionOverrides] ([RevokedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_AccountPermissionOverrides_ScopeBuildingId_ScopeApartmentId] ON [AccountPermissionOverrides] ([ScopeBuildingId], [ScopeApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentAccessGrants_Apartment_Period] ON [ApartmentAccessGrants] ([BuildingId], [ApartmentId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentAccessGrants_GrantedByAccountId] ON [ApartmentAccessGrants] ([GrantedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentAccessGrants_Person_Period] ON [ApartmentAccessGrants] ([PersonId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentAccessGrants_RevokedByAccountId] ON [ApartmentAccessGrants] ([RevokedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOccupancies_Apartment_Period] ON [ApartmentOccupancies] ([BuildingId], [ApartmentId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOccupancies_Person_Period] ON [ApartmentOccupancies] ([PersonId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOccupancies_RecordedByAccountId] ON [ApartmentOccupancies] ([RecordedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_ApartmentOccupancies_OneOpenPrimary] ON [ApartmentOccupancies] ([BuildingId], [ApartmentId]) WHERE [IsPrimary] = 1 AND [ValidToUtc] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOwnerships_Apartment_Period] ON [ApartmentOwnerships] ([BuildingId], [ApartmentId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOwnerships_CompletenessVerifiedByAccountId] ON [ApartmentOwnerships] ([CompletenessVerifiedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOwnerships_Person_Period] ON [ApartmentOwnerships] ([PersonId], [ValidFromUtc], [ValidToUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_ApartmentOwnerships_RecordedByAccountId] ON [ApartmentOwnerships] ([RecordedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_LegacyIdentityMap_Person] ON [LegacyIdentityMap] ([PersonId]) WHERE [PersonId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_LegacyIdentityMap_ReviewedByAccountId] ON [LegacyIdentityMap] ([ReviewedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_LegacyIdentityMap_Status_Source] ON [LegacyIdentityMap] ([MappingStatus], [SourceTable], [SourceSystem]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_LegacyIdentityMap_Account] ON [LegacyIdentityMap] ([AccountId]) WHERE [AccountId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Persons_PrimaryEmail] ON [Persons] ([PrimaryEmail]) WHERE [PrimaryEmail] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Persons_PrimaryPhone] ON [Persons] ([PrimaryPhone]) WHERE [PrimaryPhone] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_UserAccounts_NormalizedEmail] ON [UserAccounts] ([NormalizedEmail]) WHERE [NormalizedEmail] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_UserAccounts_ExternalLogin] ON [UserAccounts] ([ExternalProvider], [ExternalSubject]) WHERE [ExternalProvider] IS NOT NULL AND [ExternalSubject] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserCredentials_Account_Type] ON [UserCredentials] ([AccountId], [CredentialType], [RevokedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserCredentials_ReplacedByCredentialId_AccountId] ON [UserCredentials] ([ReplacedByCredentialId], [AccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRecoveryCodes_Account_Unused] ON [UserRecoveryCodes] ([AccountId], [UsedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_UserRecoveryCodes_CodeHash] ON [UserRecoveryCodes] ([CodeHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRoleAssignments_Account_Scope] ON [UserRoleAssignments] ([AccountId], [ScopeType], [ScopeBuildingId], [ScopeApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRoleAssignments_GrantedByAccountId] ON [UserRoleAssignments] ([GrantedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRoleAssignments_RevokedByAccountId] ON [UserRoleAssignments] ([RevokedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRoleAssignments_Role_Scope] ON [UserRoleAssignments] ([RoleKey], [ScopeType], [ScopeBuildingId], [ScopeApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    CREATE INDEX [IX_UserRoleAssignments_ScopeBuildingId_ScopeApartmentId] ON [UserRoleAssignments] ([ScopeBuildingId], [ScopeApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118182110_Phase06_IdentityAuthorizationFoundation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118182110_Phase06_IdentityAuthorizationFoundation', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118184850_Phase07_OwnershipRecordProvenance'
)
BEGIN
    ALTER TABLE [ApartmentOwnerships] ADD [RecordSource] tinyint NOT NULL DEFAULT CAST(0 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118184850_Phase07_OwnershipRecordProvenance'
)
BEGIN
    EXEC(N'ALTER TABLE [ApartmentOwnerships] ADD CONSTRAINT [CK_ApartmentOwnerships_RecordActor] CHECK (([RecordSource] <> 0 OR [RecordedByAccountId] IS NOT NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118184850_Phase07_OwnershipRecordProvenance'
)
BEGIN
    EXEC(N'ALTER TABLE [ApartmentOwnerships] ADD CONSTRAINT [CK_ApartmentOwnerships_RecordSource] CHECK ([RecordSource] IN (0,1,2))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118184850_Phase07_OwnershipRecordProvenance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118184850_Phase07_OwnershipRecordProvenance', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialPeriods] (
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [PeriodKey] char(7) NOT NULL,
        [TimeZoneId] nvarchar(100) NOT NULL,
        [Status] tinyint NOT NULL,
        [StartsAtUtc] datetime2(3) NOT NULL,
        [EndsAtUtc] datetime2(3) NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ClosedAtUtc] datetime2(3) NULL,
        [ClosedByAccountId] uniqueidentifier NULL,
        [CloseReason] nvarchar(500) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_FinancialPeriods] PRIMARY KEY ([PeriodId]),
        CONSTRAINT [UQ_FinancialPeriods_Period_Building] UNIQUE ([PeriodId], [BuildingId]),
        CONSTRAINT [CK_FinancialPeriods_CloseStamp] CHECK (([Status] = 0 AND [ClosedAtUtc] IS NULL AND [ClosedByAccountId] IS NULL) OR ([Status] IN (1,2) AND [ClosedAtUtc] IS NOT NULL AND [ClosedByAccountId] IS NOT NULL)),
        CONSTRAINT [CK_FinancialPeriods_Key] CHECK ([PeriodKey] LIKE '[0-9][0-9][0-9][0-9]-[01][0-9]' AND SUBSTRING([PeriodKey],6,2) BETWEEN '01' AND '12'),
        CONSTRAINT [CK_FinancialPeriods_Range] CHECK ([EndsAtUtc] > [StartsAtUtc]),
        CONSTRAINT [CK_FinancialPeriods_Status] CHECK ([Status] IN (0,1,2)),
        CONSTRAINT [FK_FinancialPeriods_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]),
        CONSTRAINT [FK_FinancialPeriods_UserAccounts_ClosedByAccountId] FOREIGN KEY ([ClosedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialReconciliationRuns] (
        [ReconciliationRunId] uniqueidentifier NOT NULL,
        [RuleVersion] nvarchar(80) NOT NULL,
        [SourceSystem] nvarchar(80) NOT NULL,
        [StartedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CompletedAtUtc] datetime2(3) NULL,
        [Status] tinyint NOT NULL,
        [StartedByAccountId] uniqueidentifier NULL,
        [SafeSummary] nvarchar(2000) NULL,
        CONSTRAINT [PK_FinancialReconciliationRuns] PRIMARY KEY ([ReconciliationRunId]),
        CONSTRAINT [CK_FinancialReconciliationRuns_Completion] CHECK (([Status] = 0 AND [CompletedAtUtc] IS NULL) OR ([Status] IN (1,2) AND [CompletedAtUtc] IS NOT NULL)),
        CONSTRAINT [CK_FinancialReconciliationRuns_Status] CHECK ([Status] IN (0,1,2)),
        CONSTRAINT [FK_FinancialReconciliationRuns_UserAccounts_StartedByAccountId] FOREIGN KEY ([StartedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [LedgerTransactions] (
        [LedgerTransactionId] uniqueidentifier NOT NULL,
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [Kind] tinyint NOT NULL,
        [Status] tinyint NOT NULL,
        [IdempotencyKey] nvarchar(128) NOT NULL,
        [SourceSystem] nvarchar(80) NULL,
        [SourceType] nvarchar(80) NULL,
        [SourceKey] nvarchar(256) NULL,
        [ReversesTransactionId] uniqueidentifier NULL,
        [ActorAccountId] uniqueidentifier NULL,
        [ActorReference] nvarchar(128) NULL,
        [Reason] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [PostedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_LedgerTransactions] PRIMARY KEY ([LedgerTransactionId]),
        CONSTRAINT [UQ_LedgerTransactions_Period_Building] UNIQUE ([LedgerTransactionId], [PeriodId], [BuildingId]),
        CONSTRAINT [CK_LedgerTransactions_Kind] CHECK ([Kind] IN (1,2,3,4,5,6,7,8)),
        CONSTRAINT [CK_LedgerTransactions_PostStamp] CHECK (([Status] IN (0,2) AND [PostedAtUtc] IS NULL) OR ([Status] = 1 AND [PostedAtUtc] IS NOT NULL)),
        CONSTRAINT [CK_LedgerTransactions_ReversalLink] CHECK (([Kind] = 7 AND [ReversesTransactionId] IS NOT NULL) OR ([Kind] <> 7 AND [ReversesTransactionId] IS NULL)),
        CONSTRAINT [CK_LedgerTransactions_SourcePair] CHECK (([SourceSystem] IS NULL AND [SourceType] IS NULL AND [SourceKey] IS NULL) OR ([SourceSystem] IS NOT NULL AND [SourceType] IS NOT NULL AND [SourceKey] IS NOT NULL)),
        CONSTRAINT [CK_LedgerTransactions_Status] CHECK ([Status] IN (0,1,2)),
        CONSTRAINT [FK_LedgerTransactions_FinancialPeriods_PeriodId_BuildingId] FOREIGN KEY ([PeriodId], [BuildingId]) REFERENCES [FinancialPeriods] ([PeriodId], [BuildingId]),
        CONSTRAINT [FK_LedgerTransactions_LedgerTransactions_ReversesTransactionId] FOREIGN KEY ([ReversesTransactionId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId]),
        CONSTRAINT [FK_LedgerTransactions_UserAccounts_ActorAccountId] FOREIGN KEY ([ActorAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialReconciliationDifferences] (
        [ReconciliationDifferenceId] uniqueidentifier NOT NULL,
        [ReconciliationRunId] uniqueidentifier NOT NULL,
        [DifferenceType] nvarchar(80) NOT NULL,
        [BuildingId] nvarchar(64) NULL,
        [ApartmentId] nvarchar(64) NULL,
        [PeriodKey] char(7) NULL,
        [SourceType] nvarchar(80) NULL,
        [SourceKey] nvarchar(256) NULL,
        [SourceAmount] decimal(19,4) NULL,
        [TargetAmount] decimal(19,4) NULL,
        [DifferenceAmount] decimal(19,4) NULL,
        [Classification] nvarchar(80) NOT NULL,
        [Disposition] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ReviewedByAccountId] uniqueidentifier NULL,
        [ReviewedAtUtc] datetime2(3) NULL,
        CONSTRAINT [PK_FinancialReconciliationDifferences] PRIMARY KEY ([ReconciliationDifferenceId]),
        CONSTRAINT [CK_FinancialReconciliationDifferences_PeriodKey] CHECK ([PeriodKey] IS NULL OR ([PeriodKey] LIKE '[0-9][0-9][0-9][0-9]-[01][0-9]' AND SUBSTRING([PeriodKey],6,2) BETWEEN '01' AND '12')),
        CONSTRAINT [CK_FinancialReconciliationDifferences_Scope] CHECK ([ApartmentId] IS NULL OR [BuildingId] IS NOT NULL),
        CONSTRAINT [FK_FinancialReconciliationDifferences_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_FinancialReconciliationDifferences_Buildings_BuildingId] FOREIGN KEY ([BuildingId]) REFERENCES [Buildings] ([Id]),
        CONSTRAINT [FK_FinancialReconciliationDifferences_FinancialReconciliationRuns_ReconciliationRunId] FOREIGN KEY ([ReconciliationRunId]) REFERENCES [FinancialReconciliationRuns] ([ReconciliationRunId]),
        CONSTRAINT [FK_FinancialReconciliationDifferences_UserAccounts_ReviewedByAccountId] FOREIGN KEY ([ReviewedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialAllocationBatches] (
        [AllocationBatchId] uniqueidentifier NOT NULL,
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [SourceTransactionId] uniqueidentifier NOT NULL,
        [BasisKey] nvarchar(80) NOT NULL,
        [AlgorithmVersion] nvarchar(80) NOT NULL,
        [InputFingerprint] varbinary(32) NOT NULL,
        [SourceAmount] decimal(19,4) NOT NULL,
        [AllocatedAmount] decimal(19,4) NOT NULL,
        [CurrencyCode] char(3) NOT NULL,
        [Status] tinyint NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CompletedAtUtc] datetime2(3) NULL,
        [CreatedByAccountId] uniqueidentifier NULL,
        CONSTRAINT [PK_FinancialAllocationBatches] PRIMARY KEY ([AllocationBatchId]),
        CONSTRAINT [UQ_FinancialAllocationBatches_Period_Building] UNIQUE ([AllocationBatchId], [PeriodId], [BuildingId]),
        CONSTRAINT [CK_FinancialAllocationBatches_Amounts] CHECK ([SourceAmount] >= 0 AND [AllocatedAmount] >= 0),
        CONSTRAINT [CK_FinancialAllocationBatches_Fingerprint] CHECK (DATALENGTH([InputFingerprint]) = 32),
        CONSTRAINT [CK_FinancialAllocationBatches_Status] CHECK ([Status] IN (0,1,2)),
        CONSTRAINT [FK_FinancialAllocationBatches_FinancialPeriods_PeriodId_BuildingId] FOREIGN KEY ([PeriodId], [BuildingId]) REFERENCES [FinancialPeriods] ([PeriodId], [BuildingId]),
        CONSTRAINT [FK_FinancialAllocationBatches_LedgerTransactions_SourceTransactionId_PeriodId_BuildingId] FOREIGN KEY ([SourceTransactionId], [PeriodId], [BuildingId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId], [PeriodId], [BuildingId]),
        CONSTRAINT [FK_FinancialAllocationBatches_UserAccounts_CreatedByAccountId] FOREIGN KEY ([CreatedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialSourceLinks] (
        [FinancialSourceLinkId] uniqueidentifier NOT NULL,
        [SourceSystem] nvarchar(80) NOT NULL,
        [SourceType] nvarchar(80) NOT NULL,
        [SourceKey] nvarchar(256) NOT NULL,
        [LedgerTransactionId] uniqueidentifier NOT NULL,
        [SourceFingerprint] varbinary(32) NULL,
        [LinkedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_FinancialSourceLinks] PRIMARY KEY ([FinancialSourceLinkId]),
        CONSTRAINT [CK_FinancialSourceLinks_Fingerprint] CHECK ([SourceFingerprint] IS NULL OR DATALENGTH([SourceFingerprint]) = 32),
        CONSTRAINT [FK_FinancialSourceLinks_LedgerTransactions_LedgerTransactionId] FOREIGN KEY ([LedgerTransactionId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [LedgerEntries] (
        [LedgerEntryId] uniqueidentifier NOT NULL,
        [LedgerTransactionId] uniqueidentifier NOT NULL,
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [EntryKind] tinyint NOT NULL,
        [SignedAmount] decimal(19,4) NOT NULL,
        [CurrencyCode] char(3) NOT NULL,
        [Description] nvarchar(500) NULL,
        [EffectiveAtUtc] datetime2(3) NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_LedgerEntries] PRIMARY KEY ([LedgerEntryId]),
        CONSTRAINT [CK_LedgerEntries_Amount] CHECK ([SignedAmount] <> 0),
        CONSTRAINT [CK_LedgerEntries_Kind] CHECK ([EntryKind] IN (1,2,3,4,5,6,7)),
        CONSTRAINT [FK_LedgerEntries_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_LedgerEntries_FinancialPeriods_PeriodId_BuildingId] FOREIGN KEY ([PeriodId], [BuildingId]) REFERENCES [FinancialPeriods] ([PeriodId], [BuildingId]),
        CONSTRAINT [FK_LedgerEntries_LedgerTransactions_LedgerTransactionId_PeriodId_BuildingId] FOREIGN KEY ([LedgerTransactionId], [PeriodId], [BuildingId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId], [PeriodId], [BuildingId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [PaymentDeposits] (
        [PaymentDepositId] uniqueidentifier NOT NULL,
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [PostedTransactionId] uniqueidentifier NULL,
        [Amount] decimal(19,4) NOT NULL,
        [CurrencyCode] char(3) NOT NULL,
        [Status] tinyint NOT NULL,
        [SubmittedAtUtc] datetime2(3) NOT NULL,
        [ConfirmedAtUtc] datetime2(3) NULL,
        [ConfirmedByAccountId] uniqueidentifier NULL,
        [CancelledAtUtc] datetime2(3) NULL,
        [CancelledByAccountId] uniqueidentifier NULL,
        [ReversedAtUtc] datetime2(3) NULL,
        [ReversedByAccountId] uniqueidentifier NULL,
        [ReversalTransactionId] uniqueidentifier NULL,
        [ResolutionReason] nvarchar(500) NULL,
        [SourceSystem] nvarchar(80) NOT NULL,
        [SourceKey] nvarchar(256) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_PaymentDeposits] PRIMARY KEY ([PaymentDepositId]),
        CONSTRAINT [CK_PaymentDeposits_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [CK_PaymentDeposits_Resolution] CHECK (([Status] = 0 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL) OR ([Status] = 1 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL) OR ([Status] = 2 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NOT NULL AND [CancelledByAccountId] IS NOT NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0) OR ([Status] = 3 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NOT NULL AND [ReversedByAccountId] IS NOT NULL AND [ReversalTransactionId] IS NOT NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0)),
        CONSTRAINT [CK_PaymentDeposits_Status] CHECK ([Status] IN (0,1,2,3)),
        CONSTRAINT [FK_PaymentDeposits_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_PaymentDeposits_FinancialPeriods_PeriodId_BuildingId] FOREIGN KEY ([PeriodId], [BuildingId]) REFERENCES [FinancialPeriods] ([PeriodId], [BuildingId]),
        CONSTRAINT [FK_PaymentDeposits_LedgerTransactions_PostedTransactionId_PeriodId_BuildingId] FOREIGN KEY ([PostedTransactionId], [PeriodId], [BuildingId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId], [PeriodId], [BuildingId]),
        CONSTRAINT [FK_PaymentDeposits_LedgerTransactions_ReversalTransactionId] FOREIGN KEY ([ReversalTransactionId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId]),
        CONSTRAINT [FK_PaymentDeposits_UserAccounts_CancelledByAccountId] FOREIGN KEY ([CancelledByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_PaymentDeposits_UserAccounts_ConfirmedByAccountId] FOREIGN KEY ([ConfirmedByAccountId]) REFERENCES [UserAccounts] ([AccountId]),
        CONSTRAINT [FK_PaymentDeposits_UserAccounts_ReversedByAccountId] FOREIGN KEY ([ReversedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE TABLE [FinancialAllocationLines] (
        [AllocationLineId] uniqueidentifier NOT NULL,
        [AllocationBatchId] uniqueidentifier NOT NULL,
        [PeriodId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [Weight] decimal(19,8) NOT NULL,
        [ExactShare] decimal(19,8) NOT NULL,
        [AllocatedAmount] decimal(19,4) NOT NULL,
        [RemainderRank] int NOT NULL,
        CONSTRAINT [PK_FinancialAllocationLines] PRIMARY KEY ([AllocationLineId]),
        CONSTRAINT [CK_FinancialAllocationLines_Amounts] CHECK ([Weight] >= 0 AND [ExactShare] >= 0 AND [AllocatedAmount] >= 0),
        CONSTRAINT [CK_FinancialAllocationLines_Rank] CHECK ([RemainderRank] >= 0),
        CONSTRAINT [FK_FinancialAllocationLines_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id]),
        CONSTRAINT [FK_FinancialAllocationLines_FinancialAllocationBatches_AllocationBatchId_PeriodId_BuildingId] FOREIGN KEY ([AllocationBatchId], [PeriodId], [BuildingId]) REFERENCES [FinancialAllocationBatches] ([AllocationBatchId], [PeriodId], [BuildingId]),
        CONSTRAINT [FK_FinancialAllocationLines_FinancialPeriods_PeriodId_BuildingId] FOREIGN KEY ([PeriodId], [BuildingId]) REFERENCES [FinancialPeriods] ([PeriodId], [BuildingId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationBatches_CreatedByAccountId] ON [FinancialAllocationBatches] ([CreatedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationBatches_PeriodId_BuildingId] ON [FinancialAllocationBatches] ([PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationBatches_Source] ON [FinancialAllocationBatches] ([PeriodId], [SourceTransactionId], [AlgorithmVersion]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationBatches_SourceTransactionId_PeriodId_BuildingId] ON [FinancialAllocationBatches] ([SourceTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationLines_AllocationBatchId_PeriodId_BuildingId] ON [FinancialAllocationLines] ([AllocationBatchId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationLines_BuildingId_ApartmentId] ON [FinancialAllocationLines] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialAllocationLines_PeriodId_BuildingId] ON [FinancialAllocationLines] ([PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_FinancialAllocationLines_Batch_Apartment] ON [FinancialAllocationLines] ([AllocationBatchId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialPeriods_ClosedByAccountId] ON [FinancialPeriods] ([ClosedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_FinancialPeriods_Building_Key] ON [FinancialPeriods] ([BuildingId], [PeriodKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialReconciliationDifferences_BuildingId_ApartmentId] ON [FinancialReconciliationDifferences] ([BuildingId], [ApartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialReconciliationDifferences_ReviewedByAccountId] ON [FinancialReconciliationDifferences] ([ReviewedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialReconciliationDifferences_Run_Scope] ON [FinancialReconciliationDifferences] ([ReconciliationRunId], [BuildingId], [PeriodKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialReconciliationRuns_StartedByAccountId] ON [FinancialReconciliationRuns] ([StartedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_FinancialSourceLinks_Transaction] ON [FinancialSourceLinks] ([LedgerTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_FinancialSourceLinks_Source] ON [FinancialSourceLinks] ([SourceSystem], [SourceType], [SourceKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerEntries_Apartment_Period] ON [LedgerEntries] ([BuildingId], [ApartmentId], [PeriodId], [EffectiveAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerEntries_LedgerTransactionId_PeriodId_BuildingId] ON [LedgerEntries] ([LedgerTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerEntries_PeriodId_BuildingId] ON [LedgerEntries] ([PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerEntries_Transaction] ON [LedgerEntries] ([LedgerTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerTransactions_ActorAccountId] ON [LedgerTransactions] ([ActorAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerTransactions_Period_Status] ON [LedgerTransactions] ([PeriodId], [Status], [CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerTransactions_PeriodId_BuildingId] ON [LedgerTransactions] ([PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_LedgerTransactions_ReversesTransactionId] ON [LedgerTransactions] ([ReversesTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_LedgerTransactions_Idempotency] ON [LedgerTransactions] ([IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_LedgerTransactions_Source] ON [LedgerTransactions] ([SourceSystem], [SourceType], [SourceKey]) WHERE [SourceKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_Apartment_Submitted] ON [PaymentDeposits] ([BuildingId], [ApartmentId], [SubmittedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_CancelledByAccountId] ON [PaymentDeposits] ([CancelledByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_ConfirmedByAccountId] ON [PaymentDeposits] ([ConfirmedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_PeriodId_BuildingId] ON [PaymentDeposits] ([PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_PostedTransactionId_PeriodId_BuildingId] ON [PaymentDeposits] ([PostedTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_ReversalTransactionId] ON [PaymentDeposits] ([ReversalTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_ReversedByAccountId] ON [PaymentDeposits] ([ReversedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_Status_Submitted] ON [PaymentDeposits] ([BuildingId], [Status], [SubmittedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PaymentDeposits_Source] ON [PaymentDeposits] ([SourceSystem], [SourceKey]) WHERE [SourceKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118213732_Phase08_FinancialLedgerFoundation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118213732_Phase08_FinancialLedgerFoundation', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    ALTER TABLE [LedgerTransactions] DROP CONSTRAINT [FK_LedgerTransactions_LedgerTransactions_ReversesTransactionId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    ALTER TABLE [PaymentDeposits] DROP CONSTRAINT [FK_PaymentDeposits_LedgerTransactions_ReversalTransactionId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    DROP INDEX [IX_PaymentDeposits_ReversalTransactionId] ON [PaymentDeposits];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    ALTER TABLE [PaymentDeposits] DROP CONSTRAINT [CK_PaymentDeposits_Resolution];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    DROP INDEX [IX_LedgerTransactions_ReversesTransactionId] ON [LedgerTransactions];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    CREATE INDEX [IX_PaymentDeposits_ReversalTransactionId_PeriodId_BuildingId] ON [PaymentDeposits] ([ReversalTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    EXEC(N'ALTER TABLE [PaymentDeposits] ADD CONSTRAINT [CK_PaymentDeposits_Resolution] CHECK (([Status] = 0 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL) OR ([Status] = 1 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL) OR ([Status] = 2 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NOT NULL AND [CancelledByAccountId] IS NOT NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0) OR ([Status] = 3 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NOT NULL AND [ReversedByAccountId] IS NOT NULL AND [ReversalTransactionId] IS NOT NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    CREATE INDEX [IX_LedgerTransactions_ReversesTransactionId_PeriodId_BuildingId] ON [LedgerTransactions] ([ReversesTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    ALTER TABLE [LedgerTransactions] ADD CONSTRAINT [FK_LedgerTransactions_LedgerTransactions_ReversesTransactionId_PeriodId_BuildingId] FOREIGN KEY ([ReversesTransactionId], [PeriodId], [BuildingId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    ALTER TABLE [PaymentDeposits] ADD CONSTRAINT [FK_PaymentDeposits_LedgerTransactions_ReversalTransactionId_PeriodId_BuildingId] FOREIGN KEY ([ReversalTransactionId], [PeriodId], [BuildingId]) REFERENCES [LedgerTransactions] ([LedgerTransactionId], [PeriodId], [BuildingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118224524_Phase08FinanceReversalScopeIntegrity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118224524_Phase08FinanceReversalScopeIntegrity', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118234143_Phase08_PaymentDepositResolutionReasonIntegrity'
)
BEGIN
    ALTER TABLE [PaymentDeposits] DROP CONSTRAINT [CK_PaymentDeposits_Resolution];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118234143_Phase08_PaymentDepositResolutionReasonIntegrity'
)
BEGIN
    EXEC(N'ALTER TABLE [PaymentDeposits] ADD CONSTRAINT [CK_PaymentDeposits_Resolution] CHECK (([Status] = 0 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL AND [ResolutionReason] IS NULL) OR ([Status] = 1 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL AND [ResolutionReason] IS NULL) OR ([Status] = 2 AND [PostedTransactionId] IS NULL AND [ConfirmedAtUtc] IS NULL AND [ConfirmedByAccountId] IS NULL AND [CancelledAtUtc] IS NOT NULL AND [CancelledByAccountId] IS NOT NULL AND [ReversedAtUtc] IS NULL AND [ReversedByAccountId] IS NULL AND [ReversalTransactionId] IS NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0) OR ([Status] = 3 AND [PostedTransactionId] IS NOT NULL AND [ConfirmedAtUtc] IS NOT NULL AND [ConfirmedByAccountId] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancelledByAccountId] IS NULL AND [ReversedAtUtc] IS NOT NULL AND [ReversedByAccountId] IS NOT NULL AND [ReversalTransactionId] IS NOT NULL AND LEN(LTRIM(RTRIM([ResolutionReason]))) > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118234143_Phase08_PaymentDepositResolutionReasonIntegrity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118234143_Phase08_PaymentDepositResolutionReasonIntegrity', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119100000_Phase09_OperationalDomainSchema'
)
BEGIN
    IF OBJECT_ID(N'dbo.PollVotingPolicies', N'U') IS NULL
    CREATE TABLE dbo.PollVotingPolicies (
        PolicyId uniqueidentifier NOT NULL CONSTRAINT PK_PollVotingPolicies PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL,
        PollId nvarchar(64) NOT NULL,
        PolicyVersion int NOT NULL,
        VotingMode tinyint NOT NULL,
        EligibilityMode tinyint NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_PollVotingPolicies_IsActive DEFAULT(1),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_PollVotingPolicies_Created DEFAULT SYSUTCDATETIME(),
        CONSTRAINT CK_PollVotingPolicies_Mode CHECK (VotingMode IN (0,1,2) AND EligibilityMode IN (0,1,2)),
        CONSTRAINT UQ_PollVotingPolicies_PollVersion UNIQUE(BuildingId, PollId, PolicyVersion)
    );
    IF OBJECT_ID(N'dbo.PollDelegations', N'U') IS NULL
    CREATE TABLE dbo.PollDelegations (
        DelegationId uniqueidentifier NOT NULL CONSTRAINT PK_PollDelegations PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, PollId nvarchar(64) NOT NULL, ApartmentId nvarchar(64) NOT NULL,
        DelegatePersonId uniqueidentifier NOT NULL, GrantedByPersonId uniqueidentifier NULL,
        ValidFromUtc datetime2(3) NOT NULL, ValidToUtc datetime2(3) NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_PollDelegations_Created DEFAULT SYSUTCDATETIME(),
        CONSTRAINT CK_PollDelegations_Validity CHECK(ValidToUtc IS NULL OR ValidToUtc > ValidFromUtc)
    );
    IF OBJECT_ID(N'dbo.PollEligibility', N'U') IS NULL
    CREATE TABLE dbo.PollEligibility (
        EligibilityId uniqueidentifier NOT NULL CONSTRAINT PK_PollEligibility PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, PollId nvarchar(64) NOT NULL,
        SubjectReference nvarchar(160) NOT NULL, CredentialHash varbinary(64) NULL,
        IssuedAtUtc datetime2(3) NOT NULL, ExpiresAtUtc datetime2(3) NOT NULL,
        ConsumedAtUtc datetime2(3) NULL, RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT CK_PollEligibility_Expiry CHECK(ExpiresAtUtc > IssuedAtUtc)
    );
    IF OBJECT_ID(N'dbo.PollBallots', N'U') IS NULL
    CREATE TABLE dbo.PollBallots (
        BallotId uniqueidentifier NOT NULL CONSTRAINT PK_PollBallots PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, PollId nvarchar(64) NOT NULL,
        BallotTokenHash varbinary(64) NOT NULL, ChoicePayload varbinary(max) NOT NULL,
        CastAtUtc datetime2(3) NOT NULL, BallotVersion int NOT NULL,
        CONSTRAINT UQ_PollBallots_Token UNIQUE(BallotTokenHash)
    );
    IF OBJECT_ID(N'dbo.PollLifecycleEvents', N'U') IS NULL
    CREATE TABLE dbo.PollLifecycleEvents (
        EventId uniqueidentifier NOT NULL CONSTRAINT PK_PollLifecycleEvents PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, PollId nvarchar(64) NOT NULL,
        EventType tinyint NOT NULL, OccurredAtUtc datetime2(3) NOT NULL,
        ActorReference nvarchar(160) NULL, Reason nvarchar(1000) NULL, MetadataJson nvarchar(max) NULL
    );

    IF OBJECT_ID(N'dbo.MaintenanceRequests', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceRequests (
        RequestId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceRequests PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, ApartmentId nvarchar(64) NULL,
        LegacyMaintenanceId nvarchar(128) NULL, Title nvarchar(200) NOT NULL,
        Description nvarchar(4000) NULL, Category nvarchar(80) NULL,
        Status tinyint NOT NULL, Priority tinyint NOT NULL,
        RequestedByPersonId uniqueidentifier NULL, RequestedByReference nvarchar(160) NULL,
        CreatedAtUtc datetime2(3) NOT NULL, UpdatedAtUtc datetime2(3) NULL, ClosedAtUtc datetime2(3) NULL,
        CONSTRAINT CK_MaintenanceRequests_Status CHECK(Status BETWEEN 0 AND 8),
        CONSTRAINT CK_MaintenanceRequests_Priority CHECK(Priority BETWEEN 0 AND 4),
        CONSTRAINT UQ_MaintenanceRequests_Legacy UNIQUE(BuildingId, LegacyMaintenanceId)
    );
    IF OBJECT_ID(N'dbo.MaintenanceAssignments', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceAssignments (
        AssignmentId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceAssignments PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL, AssigneeReference nvarchar(160) NOT NULL,
        VendorName nvarchar(200) NULL, AssignedAtUtc datetime2(3) NOT NULL,
        CompletedAtUtc datetime2(3) NULL, Notes nvarchar(1000) NULL,
        CONSTRAINT FK_MaintenanceAssignments_Request FOREIGN KEY(RequestId) REFERENCES dbo.MaintenanceRequests(RequestId)
    );
    IF OBJECT_ID(N'dbo.MaintenanceComments', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceComments (
        CommentId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceComments PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL, AuthorReference nvarchar(160) NULL,
        Visibility tinyint NOT NULL, Body nvarchar(4000) NOT NULL, CreatedAtUtc datetime2(3) NOT NULL,
        CONSTRAINT FK_MaintenanceComments_Request FOREIGN KEY(RequestId) REFERENCES dbo.MaintenanceRequests(RequestId)
    );
    IF OBJECT_ID(N'dbo.MaintenanceAttachments', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceAttachments (
        AttachmentId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceAttachments PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL, StorageKey nvarchar(500) NOT NULL,
        FileName nvarchar(260) NOT NULL, ContentType nvarchar(120) NULL,
        SizeBytes bigint NOT NULL, Sha256 varbinary(32) NULL,
        UploadedAtUtc datetime2(3) NOT NULL, UploadedByReference nvarchar(160) NULL,
        CONSTRAINT FK_MaintenanceAttachments_Request FOREIGN KEY(RequestId) REFERENCES dbo.MaintenanceRequests(RequestId),
        CONSTRAINT CK_MaintenanceAttachments_Size CHECK(SizeBytes >= 0)
    );
    IF OBJECT_ID(N'dbo.MaintenanceStatusEvents', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceStatusEvents (
        StatusEventId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceStatusEvents PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL, FromStatus tinyint NULL, ToStatus tinyint NOT NULL,
        ActorReference nvarchar(160) NULL, Reason nvarchar(1000) NULL, OccurredAtUtc datetime2(3) NOT NULL,
        CONSTRAINT FK_MaintenanceStatusEvents_Request FOREIGN KEY(RequestId) REFERENCES dbo.MaintenanceRequests(RequestId)
    );
    IF OBJECT_ID(N'dbo.MaintenanceLedgerLinks', N'U') IS NULL
    CREATE TABLE dbo.MaintenanceLedgerLinks (
        LinkId uniqueidentifier NOT NULL CONSTRAINT PK_MaintenanceLedgerLinks PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL, LedgerTransactionId uniqueidentifier NOT NULL,
        LinkType tinyint NOT NULL, CreatedAtUtc datetime2(3) NOT NULL,
        CONSTRAINT FK_MaintenanceLedgerLinks_Request FOREIGN KEY(RequestId) REFERENCES dbo.MaintenanceRequests(RequestId)
    );

    IF OBJECT_ID(N'dbo.NotificationMessages', N'U') IS NULL
    CREATE TABLE dbo.NotificationMessages (
        MessageId uniqueidentifier NOT NULL CONSTRAINT PK_NotificationMessages PRIMARY KEY,
        BuildingId nvarchar(64) NULL, LegacyNotificationId nvarchar(128) NULL,
        Title nvarchar(250) NULL, Body nvarchar(4000) NOT NULL,
        Channel tinyint NOT NULL, Origin nvarchar(80) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, ExpiresAtUtc datetime2(3) NULL,
        CONSTRAINT UQ_NotificationMessages_Legacy UNIQUE(LegacyNotificationId)
    );
    IF OBJECT_ID(N'dbo.NotificationRecipients', N'U') IS NULL
    CREATE TABLE dbo.NotificationRecipients (
        RecipientId uniqueidentifier NOT NULL CONSTRAINT PK_NotificationRecipients PRIMARY KEY,
        MessageId uniqueidentifier NOT NULL, RecipientType tinyint NOT NULL,
        RecipientReference nvarchar(160) NOT NULL, ApartmentId nvarchar(64) NULL,
        CreatedAtUtc datetime2(3) NOT NULL,
        CONSTRAINT FK_NotificationRecipients_Message FOREIGN KEY(MessageId) REFERENCES dbo.NotificationMessages(MessageId)
    );
    IF OBJECT_ID(N'dbo.NotificationDeliveries', N'U') IS NULL
    CREATE TABLE dbo.NotificationDeliveries (
        DeliveryId uniqueidentifier NOT NULL CONSTRAINT PK_NotificationDeliveries PRIMARY KEY,
        RecipientId uniqueidentifier NOT NULL, AttemptNumber int NOT NULL,
        Provider nvarchar(80) NOT NULL, Status tinyint NOT NULL,
        AttemptedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL,
        ProviderReference nvarchar(200) NULL, SafeErrorCode nvarchar(100) NULL,
        CONSTRAINT FK_NotificationDeliveries_Recipient FOREIGN KEY(RecipientId) REFERENCES dbo.NotificationRecipients(RecipientId),
        CONSTRAINT UQ_NotificationDeliveries_Attempt UNIQUE(RecipientId, AttemptNumber)
    );
    IF OBJECT_ID(N'dbo.NotificationReadStates', N'U') IS NULL
    CREATE TABLE dbo.NotificationReadStates (
        ReadStateId uniqueidentifier NOT NULL CONSTRAINT PK_NotificationReadStates PRIMARY KEY,
        RecipientId uniqueidentifier NOT NULL, ReadAtUtc datetime2(3) NULL,
        DismissedAtUtc datetime2(3) NULL,
        CONSTRAINT FK_NotificationReadStates_Recipient FOREIGN KEY(RecipientId) REFERENCES dbo.NotificationRecipients(RecipientId),
        CONSTRAINT UQ_NotificationReadStates_Recipient UNIQUE(RecipientId)
    );
    IF OBJECT_ID(N'dbo.NotificationPreferences', N'U') IS NULL
    CREATE TABLE dbo.NotificationPreferences (
        PreferenceId uniqueidentifier NOT NULL CONSTRAINT PK_NotificationPreferences PRIMARY KEY,
        SubjectType tinyint NOT NULL, SubjectReference nvarchar(160) NOT NULL,
        Channel tinyint NOT NULL, IsEnabled bit NOT NULL,
        UpdatedAtUtc datetime2(3) NOT NULL,
        CONSTRAINT UQ_NotificationPreferences_Subject UNIQUE(SubjectType, SubjectReference, Channel)
    );

    IF OBJECT_ID(N'dbo.PresenceSessions', N'U') IS NULL
    CREATE TABLE dbo.PresenceSessions (
        PresenceSessionId uniqueidentifier NOT NULL CONSTRAINT PK_PresenceSessions PRIMARY KEY,
        AccountId uniqueidentifier NULL, LegacyUid nvarchar(128) NULL,
        BuildingId nvarchar(64) NULL, ApartmentId nvarchar(64) NULL,
        DeviceReference nvarchar(200) NULL, StartedAtUtc datetime2(3) NOT NULL,
        LastSeenAtUtc datetime2(3) NOT NULL, ExpiresAtUtc datetime2(3) NOT NULL,
        EndedAtUtc datetime2(3) NULL, Status tinyint NOT NULL
    );
    IF OBJECT_ID(N'dbo.PresenceHeartbeats', N'U') IS NULL
    CREATE TABLE dbo.PresenceHeartbeats (
        HeartbeatId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_PresenceHeartbeats PRIMARY KEY,
        PresenceSessionId uniqueidentifier NOT NULL, ObservedAtUtc datetime2(3) NOT NULL,
        Signal tinyint NOT NULL,
        CONSTRAINT FK_PresenceHeartbeats_Session FOREIGN KEY(PresenceSessionId) REFERENCES dbo.PresenceSessions(PresenceSessionId)
    );

    IF OBJECT_ID(N'dbo.QrCapabilities', N'U') IS NULL
    CREATE TABLE dbo.QrCapabilities (
        CapabilityId uniqueidentifier NOT NULL CONSTRAINT PK_QrCapabilities PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, ApartmentId nvarchar(64) NULL,
        TargetType tinyint NOT NULL, TargetReference nvarchar(160) NOT NULL,
        TokenHash varbinary(64) NOT NULL, IssuedAtUtc datetime2(3) NOT NULL,
        ExpiresAtUtc datetime2(3) NOT NULL, MaxUses int NOT NULL,
        RevokedAtUtc datetime2(3) NULL, RevokedByReference nvarchar(160) NULL,
        CONSTRAINT UQ_QrCapabilities_Token UNIQUE(TokenHash),
        CONSTRAINT CK_QrCapabilities_Validity CHECK(ExpiresAtUtc > IssuedAtUtc AND MaxUses > 0)
    );
    IF OBJECT_ID(N'dbo.QrCapabilityUses', N'U') IS NULL
    CREATE TABLE dbo.QrCapabilityUses (
        UseId uniqueidentifier NOT NULL CONSTRAINT PK_QrCapabilityUses PRIMARY KEY,
        CapabilityId uniqueidentifier NOT NULL, UsedAtUtc datetime2(3) NOT NULL,
        UseReference nvarchar(160) NULL, Outcome tinyint NOT NULL,
        CONSTRAINT FK_QrCapabilityUses_Capability FOREIGN KEY(CapabilityId) REFERENCES dbo.QrCapabilities(CapabilityId)
    );
    IF OBJECT_ID(N'dbo.GuestAccessSessions', N'U') IS NULL
    CREATE TABLE dbo.GuestAccessSessions (
        GuestSessionId uniqueidentifier NOT NULL CONSTRAINT PK_GuestAccessSessions PRIMARY KEY,
        CapabilityId uniqueidentifier NOT NULL, GuestReference nvarchar(160) NULL,
        StartedAtUtc datetime2(3) NOT NULL, ExpiresAtUtc datetime2(3) NOT NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT FK_GuestAccessSessions_Capability FOREIGN KEY(CapabilityId) REFERENCES dbo.QrCapabilities(CapabilityId)
    );

    IF OBJECT_ID(N'dbo.MediaCredentialReferences', N'U') IS NULL
    CREATE TABLE dbo.MediaCredentialReferences (
        CredentialReferenceId uniqueidentifier NOT NULL CONSTRAINT PK_MediaCredentialReferences PRIMARY KEY,
        BuildingId nvarchar(64) NOT NULL, DvrLegacyId nvarchar(128) NULL,
        VaultProvider nvarchar(80) NOT NULL, VaultSecretReference nvarchar(500) NOT NULL,
        KeyVersion nvarchar(100) NOT NULL, CreatedAtUtc datetime2(3) NOT NULL,
        RotatedAtUtc datetime2(3) NULL, RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT UQ_MediaCredentialReferences_Legacy UNIQUE(DvrLegacyId)
    );
    IF OBJECT_ID(N'dbo.MediaProvisioningOperations', N'U') IS NULL
    CREATE TABLE dbo.MediaProvisioningOperations (
        OperationId uniqueidentifier NOT NULL CONSTRAINT PK_MediaProvisioningOperations PRIMARY KEY,
        CredentialReferenceId uniqueidentifier NULL, DvrLegacyId nvarchar(128) NULL,
        OperationType tinyint NOT NULL, Status tinyint NOT NULL,
        RequestedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL,
        Attempts int NOT NULL, SafeErrorCode nvarchar(100) NULL,
        CONSTRAINT FK_MediaProvisioningOperations_Credential FOREIGN KEY(CredentialReferenceId) REFERENCES dbo.MediaCredentialReferences(CredentialReferenceId)
    );
    IF OBJECT_ID(N'dbo.MediaAccessSessions', N'U') IS NULL
    CREATE TABLE dbo.MediaAccessSessions (
        MediaAccessSessionId uniqueidentifier NOT NULL CONSTRAINT PK_MediaAccessSessions PRIMARY KEY,
        AccountId uniqueidentifier NULL, CameraLegacyId nvarchar(128) NULL,
        SessionReference nvarchar(200) NOT NULL, IssuedAtUtc datetime2(3) NOT NULL,
        ExpiresAtUtc datetime2(3) NOT NULL, RevokedAtUtc datetime2(3) NULL
    );

    IF OBJECT_ID(N'dbo.ProtectedIntegrationSecrets', N'U') IS NULL
    CREATE TABLE dbo.ProtectedIntegrationSecrets (
        SecretId uniqueidentifier NOT NULL CONSTRAINT PK_ProtectedIntegrationSecrets PRIMARY KEY,
        ScopeType tinyint NOT NULL, ScopeReference nvarchar(160) NOT NULL,
        Provider nvarchar(100) NOT NULL, SecretName nvarchar(160) NOT NULL,
        Ciphertext varbinary(max) NOT NULL, KeyVersion nvarchar(100) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, RotatedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT UQ_ProtectedIntegrationSecrets_Scope UNIQUE(ScopeType, ScopeReference, Provider, SecretName)
    );
    IF OBJECT_ID(N'dbo.UserPreferences', N'U') IS NULL
    CREATE TABLE dbo.UserPreferences (
        PreferenceId uniqueidentifier NOT NULL CONSTRAINT PK_UserPreferences PRIMARY KEY,
        AccountId uniqueidentifier NOT NULL, PreferenceKey nvarchar(120) NOT NULL,
        PreferenceJson nvarchar(2000) NOT NULL, UpdatedAtUtc datetime2(3) NOT NULL,
        CONSTRAINT UQ_UserPreferences_Account_Key UNIQUE(AccountId, PreferenceKey)
    );
    IF OBJECT_ID(N'dbo.DocumentAssets', N'U') IS NULL
    CREATE TABLE dbo.DocumentAssets (
        DocumentId uniqueidentifier NOT NULL CONSTRAINT PK_DocumentAssets PRIMARY KEY,
        BuildingId nvarchar(64) NULL, OwnerReference nvarchar(160) NULL,
        StorageKey nvarchar(500) NOT NULL, FileName nvarchar(260) NOT NULL,
        ContentType nvarchar(120) NULL, SizeBytes bigint NOT NULL,
        Sha256 varbinary(32) NULL, Classification tinyint NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, RetainUntilUtc datetime2(3) NULL,
        CONSTRAINT CK_DocumentAssets_Size CHECK(SizeBytes >= 0)
    );
    IF OBJECT_ID(N'dbo.DocumentAccessGrants', N'U') IS NULL
    CREATE TABLE dbo.DocumentAccessGrants (
        GrantId uniqueidentifier NOT NULL CONSTRAINT PK_DocumentAccessGrants PRIMARY KEY,
        DocumentId uniqueidentifier NOT NULL, SubjectReference nvarchar(160) NOT NULL,
        GrantedAtUtc datetime2(3) NOT NULL, ExpiresAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT FK_DocumentAccessGrants_Document FOREIGN KEY(DocumentId) REFERENCES dbo.DocumentAssets(DocumentId)
    );
    IF OBJECT_ID(N'dbo.FileProcessingJobs', N'U') IS NULL
    CREATE TABLE dbo.FileProcessingJobs (
        JobId uniqueidentifier NOT NULL CONSTRAINT PK_FileProcessingJobs PRIMARY KEY,
        DocumentId uniqueidentifier NOT NULL, JobType tinyint NOT NULL, Status tinyint NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL,
        Attempts int NOT NULL, SafeErrorCode nvarchar(100) NULL,
        CONSTRAINT FK_FileProcessingJobs_Document FOREIGN KEY(DocumentId) REFERENCES dbo.DocumentAssets(DocumentId)
    );

    IF OBJECT_ID(N'dbo.AuditEvents', N'U') IS NULL
    CREATE TABLE dbo.AuditEvents (
        AuditEventId uniqueidentifier NOT NULL CONSTRAINT PK_AuditEvents PRIMARY KEY,
        OccurredAtUtc datetime2(3) NOT NULL, ActorAccountId uniqueidentifier NULL,
        ActorReference nvarchar(160) NULL, BuildingId nvarchar(64) NULL,
        EventCategory nvarchar(80) NOT NULL, EventType nvarchar(120) NOT NULL,
        ResourceType nvarchar(100) NULL, ResourceReference nvarchar(200) NULL,
        CorrelationId nvarchar(100) NULL, Outcome tinyint NOT NULL,
        SafeDetailsJson nvarchar(max) NULL, PreviousHash varbinary(32) NULL,
        EventHash varbinary(32) NULL
    );
    CREATE INDEX IX_AuditEvents_OccurredAt ON dbo.AuditEvents(OccurredAtUtc DESC, AuditEventId);
    CREATE INDEX IX_AuditEvents_Resource ON dbo.AuditEvents(ResourceType, ResourceReference, OccurredAtUtc DESC);
    IF OBJECT_ID(N'dbo.OutboxMessages', N'U') IS NULL
    CREATE TABLE dbo.OutboxMessages (
        OutboxMessageId uniqueidentifier NOT NULL CONSTRAINT PK_OutboxMessages PRIMARY KEY,
        MessageType nvarchar(160) NOT NULL, AggregateType nvarchar(120) NOT NULL,
        AggregateReference nvarchar(200) NOT NULL, PayloadJson nvarchar(max) NOT NULL,
        IdempotencyKey nvarchar(200) NOT NULL, OccurredAtUtc datetime2(3) NOT NULL,
        AvailableAtUtc datetime2(3) NOT NULL, ProcessedAtUtc datetime2(3) NULL,
        Attempts int NOT NULL, LastSafeErrorCode nvarchar(100) NULL,
        CONSTRAINT UQ_OutboxMessages_Idempotency UNIQUE(IdempotencyKey)
    );
    CREATE INDEX IX_OutboxMessages_Pending ON dbo.OutboxMessages(AvailableAtUtc, OccurredAtUtc) WHERE ProcessedAtUtc IS NULL;
    IF OBJECT_ID(N'dbo.InboxMessages', N'U') IS NULL
    CREATE TABLE dbo.InboxMessages (
        InboxMessageId uniqueidentifier NOT NULL CONSTRAINT PK_InboxMessages PRIMARY KEY,
        Consumer nvarchar(160) NOT NULL, MessageId nvarchar(200) NOT NULL,
        ReceivedAtUtc datetime2(3) NOT NULL, ProcessedAtUtc datetime2(3) NULL,
        Outcome tinyint NOT NULL, SafeErrorCode nvarchar(100) NULL,
        CONSTRAINT UQ_InboxMessages_Consumer_Message UNIQUE(Consumer, MessageId)
    );

    IF OBJECT_ID(N'dbo.BackupJobs', N'U') IS NULL
    CREATE TABLE dbo.BackupJobs (
        BackupJobId uniqueidentifier NOT NULL CONSTRAINT PK_BackupJobs PRIMARY KEY,
        JobType tinyint NOT NULL, Status tinyint NOT NULL,
        StartedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL,
        RequestedByReference nvarchar(160) NULL, DatabaseReference nvarchar(200) NOT NULL,
        BackupArtifactId uniqueidentifier NULL, SafeErrorCode nvarchar(100) NULL
    );
    IF OBJECT_ID(N'dbo.BackupArtifacts', N'U') IS NULL
    CREATE TABLE dbo.BackupArtifacts (
        BackupArtifactId uniqueidentifier NOT NULL CONSTRAINT PK_BackupArtifacts PRIMARY KEY,
        StorageReference nvarchar(500) NOT NULL, Sha256 varbinary(32) NOT NULL,
        SizeBytes bigint NOT NULL, CreatedAtUtc datetime2(3) NOT NULL,
        RetainUntilUtc datetime2(3) NULL, EncryptionKeyVersion nvarchar(100) NULL,
        CONSTRAINT CK_BackupArtifacts_Size CHECK(SizeBytes >= 0)
    );
    IF OBJECT_ID(N'dbo.BackupRetentionEvents', N'U') IS NULL
    CREATE TABLE dbo.BackupRetentionEvents (
        RetentionEventId uniqueidentifier NOT NULL CONSTRAINT PK_BackupRetentionEvents PRIMARY KEY,
        BackupArtifactId uniqueidentifier NOT NULL, EventType tinyint NOT NULL,
        OccurredAtUtc datetime2(3) NOT NULL, ActorReference nvarchar(160) NULL,
        Reason nvarchar(1000) NULL,
        CONSTRAINT FK_BackupRetentionEvents_Artifact FOREIGN KEY(BackupArtifactId) REFERENCES dbo.BackupArtifacts(BackupArtifactId)
    );
    IF OBJECT_ID(N'dbo.RestoreOperations', N'U') IS NULL
    CREATE TABLE dbo.RestoreOperations (
        RestoreOperationId uniqueidentifier NOT NULL CONSTRAINT PK_RestoreOperations PRIMARY KEY,
        BackupArtifactId uniqueidentifier NOT NULL, TargetDatabase nvarchar(200) NOT NULL,
        Status tinyint NOT NULL, RequestedAtUtc datetime2(3) NOT NULL,
        ApprovedAtUtc datetime2(3) NULL, ApprovedByReference nvarchar(160) NULL,
        StartedAtUtc datetime2(3) NULL, CompletedAtUtc datetime2(3) NULL,
        SafeErrorCode nvarchar(100) NULL,
        CONSTRAINT FK_RestoreOperations_Artifact FOREIGN KEY(BackupArtifactId) REFERENCES dbo.BackupArtifacts(BackupArtifactId)
    );

    IF OBJECT_ID(N'dbo.ImportBatches', N'U') IS NULL
    CREATE TABLE dbo.ImportBatches (
        ImportBatchId uniqueidentifier NOT NULL CONSTRAINT PK_ImportBatches PRIMARY KEY,
        ImportType nvarchar(100) NOT NULL, SourceFingerprint varbinary(32) NOT NULL,
        RequestedByReference nvarchar(160) NULL, Status tinyint NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL
    );
    IF OBJECT_ID(N'dbo.ImportRows', N'U') IS NULL
    CREATE TABLE dbo.ImportRows (
        ImportRowId uniqueidentifier NOT NULL CONSTRAINT PK_ImportRows PRIMARY KEY,
        ImportBatchId uniqueidentifier NOT NULL, SourceRowKey nvarchar(200) NOT NULL,
        RowFingerprint varbinary(32) NOT NULL, Status tinyint NOT NULL,
        SafeErrorCode nvarchar(100) NULL, TargetReference nvarchar(200) NULL,
        CONSTRAINT FK_ImportRows_Batch FOREIGN KEY(ImportBatchId) REFERENCES dbo.ImportBatches(ImportBatchId),
        CONSTRAINT UQ_ImportRows_Source UNIQUE(ImportBatchId, SourceRowKey)
    );
    IF OBJECT_ID(N'dbo.ExportJobs', N'U') IS NULL
    CREATE TABLE dbo.ExportJobs (
        ExportJobId uniqueidentifier NOT NULL CONSTRAINT PK_ExportJobs PRIMARY KEY,
        RequestedByReference nvarchar(160) NULL, ScopeJson nvarchar(2000) NOT NULL,
        Format nvarchar(20) NOT NULL, Status tinyint NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL, CompletedAtUtc datetime2(3) NULL,
        ExpiresAtUtc datetime2(3) NULL, ArtifactStorageKey nvarchar(500) NULL
    );

    IF OBJECT_ID(N'dbo.LegacyDataMigrationMap', N'U') IS NULL
    CREATE TABLE dbo.LegacyDataMigrationMap (
        MigrationMapId uniqueidentifier NOT NULL CONSTRAINT PK_LegacyDataMigrationMap PRIMARY KEY,
        SourceSystem nvarchar(80) NOT NULL, SourceTable nvarchar(128) NOT NULL,
        SourceKey nvarchar(256) NOT NULL, TargetTable nvarchar(128) NOT NULL,
        TargetKey nvarchar(256) NULL, SourceFingerprint varbinary(32) NULL,
        Outcome tinyint NOT NULL, Disposition nvarchar(80) NOT NULL,
        MigratedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_LegacyDataMigrationMap_Date DEFAULT SYSUTCDATETIME(),
        SafeNote nvarchar(500) NULL,
        CONSTRAINT UQ_LegacyDataMigrationMap_Source UNIQUE(SourceSystem, SourceTable, SourceKey)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119100000_Phase09_OperationalDomainSchema'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119100000_Phase09_OperationalDomainSchema', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119130000_Phase10_OperationalNullableUniqueIndexes'
)
BEGIN
    IF OBJECT_ID(N'dbo.MaintenanceRequests', N'U') IS NOT NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.MaintenanceRequests') AND name = N'UQ_MaintenanceRequests_Legacy')
            ALTER TABLE dbo.MaintenanceRequests DROP CONSTRAINT UQ_MaintenanceRequests_Legacy;
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MaintenanceRequests') AND name = N'UX_MaintenanceRequests_Legacy')
            CREATE UNIQUE INDEX UX_MaintenanceRequests_Legacy
                ON dbo.MaintenanceRequests(BuildingId, LegacyMaintenanceId)
                WHERE LegacyMaintenanceId IS NOT NULL;
    END;

    IF OBJECT_ID(N'dbo.NotificationMessages', N'U') IS NOT NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.NotificationMessages') AND name = N'UQ_NotificationMessages_Legacy')
            ALTER TABLE dbo.NotificationMessages DROP CONSTRAINT UQ_NotificationMessages_Legacy;
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.NotificationMessages') AND name = N'UX_NotificationMessages_Legacy')
            CREATE UNIQUE INDEX UX_NotificationMessages_Legacy
                ON dbo.NotificationMessages(LegacyNotificationId)
                WHERE LegacyNotificationId IS NOT NULL;
    END;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119130000_Phase10_OperationalNullableUniqueIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119130000_Phase10_OperationalNullableUniqueIndexes', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119140000_Phase14_BackupScheduleConfiguration'
)
BEGIN
    IF OBJECT_ID(N'dbo.BackupScheduleConfigurations', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.BackupScheduleConfigurations (
            ConfigurationId uniqueidentifier NOT NULL CONSTRAINT PK_BackupScheduleConfigurations PRIMARY KEY,
            LegacySettingId nvarchar(20) NOT NULL,
            IsEnabled bit NOT NULL,
            Frequency nvarchar(20) NOT NULL,
            ScheduledHour int NOT NULL,
            DayOfWeek int NULL,
            DayOfMonth int NULL,
            CollectionsJson nvarchar(max) NOT NULL,
            MaxBackupsToKeep int NOT NULL,
            LastRunAtUtc datetime2(3) NULL,
            LastRunStatus nvarchar(30) NULL,
            UpdatedAtUtc datetime2(3) NULL,
            UpdatedByReference nvarchar(128) NULL,
            ImportedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_BackupScheduleConfigurations_Imported DEFAULT SYSUTCDATETIME(),
            CONSTRAINT UQ_BackupScheduleConfigurations_Legacy UNIQUE(LegacySettingId),
            CONSTRAINT CK_BackupScheduleConfigurations_Hour CHECK(ScheduledHour BETWEEN 0 AND 23),
            CONSTRAINT CK_BackupScheduleConfigurations_DayOfWeek CHECK(DayOfWeek IS NULL OR DayOfWeek BETWEEN 0 AND 6),
            CONSTRAINT CK_BackupScheduleConfigurations_DayOfMonth CHECK(DayOfMonth IS NULL OR DayOfMonth BETWEEN 1 AND 31),
            CONSTRAINT CK_BackupScheduleConfigurations_Retention CHECK(MaxBackupsToKeep BETWEEN 1 AND 30)
        );
    END;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119140000_Phase14_BackupScheduleConfiguration'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119140000_Phase14_BackupScheduleConfiguration', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119150000_Phase15_PresenceLegacyObservation'
)
BEGIN
    IF OBJECT_ID(N'dbo.PresenceSessions', N'U') IS NULL
        THROW 51015, 'Phase09 PresenceSessions table is missing.', 1;

    IF EXISTS (
        SELECT 1 FROM sys.columns
        WHERE object_id = OBJECT_ID(N'dbo.PresenceSessions')
          AND name = N'StartedAtUtc' AND is_nullable = 0
    )
        ALTER TABLE dbo.PresenceSessions ALTER COLUMN StartedAtUtc datetime2(3) NULL;

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.PresenceSessions')
          AND name = N'IX_PresenceSessions_LegacyUid'
    )
        CREATE INDEX IX_PresenceSessions_LegacyUid
            ON dbo.PresenceSessions(LegacyUid);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119150000_Phase15_PresenceLegacyObservation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119150000_Phase15_PresenceLegacyObservation', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119160000_Phase16_QRCapabilityBackfill'
)
BEGIN
    IF OBJECT_ID(N'dbo.QrCapabilities',N'U') IS NULL OR OBJECT_ID(N'dbo.QrCapabilityUses',N'U') IS NULL
     THROW 51016,'Phase09 QR target schema is missing.',1;
    IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.QrCapabilities') AND name=N'IX_QrCapabilities_LegacyTokenHash')
     CREATE INDEX IX_QrCapabilities_LegacyTokenHash ON dbo.QrCapabilities(TokenHash);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119160000_Phase16_QRCapabilityBackfill'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119160000_Phase16_QRCapabilityBackfill', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119170000_Phase17_LegacyPollEvidence'
)
BEGIN
    IF OBJECT_ID(N'dbo.PollLifecycleEvents',N'U') IS NULL
     THROW 51017,'Phase09 PollLifecycleEvents table is missing.',1;
    IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.PollLifecycleEvents') AND name=N'IX_PollLifecycleEvents_LegacyPoll')
     CREATE INDEX IX_PollLifecycleEvents_LegacyPoll ON dbo.PollLifecycleEvents(BuildingId,PollId,OccurredAtUtc);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119170000_Phase17_LegacyPollEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119170000_Phase17_LegacyPollEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119180000_Phase18_MediaInventoryEvidence'
)
BEGIN
    IF OBJECT_ID(N'dbo.LegacyOperationalRecords',N'U') IS NULL
    CREATE TABLE dbo.LegacyOperationalRecords(
     LegacyOperationalRecordId uniqueidentifier NOT NULL CONSTRAINT PK_LegacyOperationalRecords PRIMARY KEY,
     SourceSystem nvarchar(80) NOT NULL,
     SourceTable nvarchar(128) NOT NULL,
     SourceKey nvarchar(256) NOT NULL,
     BuildingId nvarchar(64) NULL,
     PayloadJson nvarchar(max) NOT NULL,
     SourceFingerprint varbinary(32) NOT NULL,
     ImportedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_LegacyOperationalRecords_Imported DEFAULT SYSUTCDATETIME(),
     CONSTRAINT UQ_LegacyOperationalRecords_Source UNIQUE(SourceSystem,SourceTable,SourceKey),
     CONSTRAINT CK_LegacyOperationalRecords_Json CHECK(ISJSON(PayloadJson)=1)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119180000_Phase18_MediaInventoryEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119180000_Phase18_MediaInventoryEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119190000_Phase19_RuntimeCutoverIndexes'
)
BEGIN
    IF OBJECT_ID(N'dbo.PresenceSessions', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PresenceSessions') AND name = N'IX_PresenceSessions_Building_Apartment_LastSeen')
        CREATE INDEX IX_PresenceSessions_Building_Apartment_LastSeen
            ON dbo.PresenceSessions(BuildingId, ApartmentId, LastSeenAtUtc DESC);

    IF OBJECT_ID(N'dbo.PresenceSessions', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PresenceSessions') AND name = N'IX_PresenceSessions_LegacyUid_Status_LastSeen')
        CREATE INDEX IX_PresenceSessions_LegacyUid_Status_LastSeen
            ON dbo.PresenceSessions(LegacyUid, Status, LastSeenAtUtc DESC);

    IF OBJECT_ID(N'dbo.PresenceHeartbeats', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PresenceHeartbeats') AND name = N'IX_PresenceHeartbeats_Session_Observed')
        CREATE INDEX IX_PresenceHeartbeats_Session_Observed
            ON dbo.PresenceHeartbeats(PresenceSessionId, ObservedAtUtc DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119190000_Phase19_RuntimeCutoverIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119190000_Phase19_RuntimeCutoverIndexes', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119190000_Phase19_UserPermissionEvidence'
)
BEGIN
    IF OBJECT_ID(N'dbo.LegacyOperationalRecords',N'U') IS NULL
     THROW 51019,'Phase18 LegacyOperationalRecords table is missing.',1;
    IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.LegacyOperationalRecords') AND name=N'IX_LegacyOperationalRecords_Permission')
     CREATE INDEX IX_LegacyOperationalRecords_Permission ON dbo.LegacyOperationalRecords(SourceTable,SourceKey);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119190000_Phase19_UserPermissionEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119190000_Phase19_UserPermissionEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119200000_Phase20_IdentityProfileEvidence'
)
BEGIN
    IF OBJECT_ID(N'dbo.LegacyOperationalRecords',N'U') IS NULL
     THROW 51020,'Phase18 LegacyOperationalRecords table is missing.',1;
    IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.LegacyOperationalRecords') AND name=N'IX_LegacyOperationalRecords_IdentitySource')
     CREATE INDEX IX_LegacyOperationalRecords_IdentitySource ON dbo.LegacyOperationalRecords(SourceTable,BuildingId,SourceKey);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119200000_Phase20_IdentityProfileEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119200000_Phase20_IdentityProfileEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119210000_Phase21_GlobalApplicationSettings'
)
BEGIN
    IF OBJECT_ID(N'dbo.GlobalApplicationSettings',N'U') IS NULL
    CREATE TABLE dbo.GlobalApplicationSettings(
     SettingsId nvarchar(64) NOT NULL CONSTRAINT PK_GlobalApplicationSettings PRIMARY KEY,
     AppName nvarchar(200) NOT NULL,
     DefaultLanguage nvarchar(16) NOT NULL,
     EnablePolls bit NOT NULL,
     EnableMaintenance bit NOT NULL,
     EnableOcr bit NOT NULL,
     EnableQrAccess bit NOT NULL,
     EnableWhatsApp bit NOT NULL,
     SessionTimeoutDays int NOT NULL,
     MaxPinAttempts int NOT NULL,
     StorageMode nvarchar(32) NOT NULL,
     UpdatedAtUtc datetime2(3) NULL,
     UpdatedByReference nvarchar(160) NULL,
     ImportedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_GlobalApplicationSettings_Imported DEFAULT SYSUTCDATETIME(),
     CONSTRAINT CK_GlobalApplicationSettings_SessionTimeout CHECK(SessionTimeoutDays BETWEEN 1 AND 365),
     CONSTRAINT CK_GlobalApplicationSettings_PinAttempts CHECK(MaxPinAttempts BETWEEN 1 AND 100)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119210000_Phase21_GlobalApplicationSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119210000_Phase21_GlobalApplicationSettings', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119220000_Phase34_SystemReviewedIdentityEvidence'
)
BEGIN
    ALTER TABLE dbo.LegacyIdentityMap DROP CONSTRAINT CK_LegacyIdentityMap_ResolvedReview;
    ALTER TABLE dbo.LegacyIdentityMap DROP CONSTRAINT CK_LegacyIdentityMap_ReviewStamp;

    ALTER TABLE dbo.LegacyIdentityMap WITH CHECK ADD CONSTRAINT CK_LegacyIdentityMap_ResolvedReview
    CHECK
    (
        [MappingStatus] NOT IN (1,2)
        OR
        (
            [ReviewedAtUtc] IS NOT NULL
            AND
            (
                [ReviewedByAccountId] IS NOT NULL
                OR [MatchMethod] IN (N'user-confirmed-separate-population', N'system-exact-source-identity')
            )
            AND [ReviewReason] IS NOT NULL
            AND LEN(LTRIM(RTRIM([ReviewReason]))) > 0
            AND [EvidenceReference] IS NOT NULL
            AND LEN(LTRIM(RTRIM([EvidenceReference]))) > 0
        )
    );

    ALTER TABLE dbo.LegacyIdentityMap WITH CHECK ADD CONSTRAINT CK_LegacyIdentityMap_ReviewStamp
    CHECK
    (
        ([ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL)
        OR
        (
            [ReviewedAtUtc] IS NOT NULL
            AND
            (
                [ReviewedByAccountId] IS NOT NULL
                OR [MatchMethod] IN (N'user-confirmed-separate-population', N'system-exact-source-identity')
            )
        )
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119220000_Phase34_SystemReviewedIdentityEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119220000_Phase34_SystemReviewedIdentityEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119230000_Phase20_AggregateAuditQueryIndex'
)
BEGIN
    IF OBJECT_ID(N'dbo.AuditEvents', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AuditEvents') AND name = N'IX_AuditEvents_Building_Category_Resource_Time')
        CREATE INDEX IX_AuditEvents_Building_Category_Resource_Time
            ON dbo.AuditEvents(BuildingId, EventCategory, ResourceType, OccurredAtUtc DESC, AuditEventId DESC)
            INCLUDE (ResourceReference, ActorReference, Outcome);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119230000_Phase20_AggregateAuditQueryIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119230000_Phase20_AggregateAuditQueryIndex', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119235000_Phase55_ResidentInitialPinChange'
)
BEGIN
    ALTER TABLE [UserAccounts] ADD [MustChangePin] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119235000_Phase55_ResidentInitialPinChange'
)
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.RoleDefinitions WHERE RoleKey = N'resident')
    BEGIN
        INSERT dbo.RoleDefinitions(RoleKey, DisplayName, IsSystemRole, IsActive)
        VALUES (N'resident', N'Resident', 1, 1);
    END
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119235000_Phase55_ResidentInitialPinChange'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119235000_Phase55_ResidentInitialPinChange', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase21_DepositSubmissionEvidence'
)
BEGIN
    ALTER TABLE [PaymentDeposits] ADD [Note] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase21_DepositSubmissionEvidence'
)
BEGIN
    ALTER TABLE [PaymentDeposits] ADD [ReceiptMetadataJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase21_DepositSubmissionEvidence'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120010000_Phase21_DepositSubmissionEvidence', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase22_AuditCorrelationIndex'
)
BEGIN
    IF OBJECT_ID(N'dbo.AuditEvents', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AuditEvents') AND name = N'IX_AuditEvents_Correlation_Time')
        CREATE INDEX IX_AuditEvents_Correlation_Time
            ON dbo.AuditEvents(CorrelationId, OccurredAtUtc DESC, AuditEventId DESC)
            INCLUDE (BuildingId, EventCategory, EventType, Outcome);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase22_AuditCorrelationIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120010000_Phase22_AuditCorrelationIndex', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase22_TargetPollDefinitions'
)
BEGIN
    IF OBJECT_ID(N'dbo.PollDefinitions', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.PollDefinitions
        (
            BuildingId nvarchar(64) NOT NULL,
            Id nvarchar(128) NOT NULL,
            Question nvarchar(300) NOT NULL,
            Description nvarchar(2000) NOT NULL CONSTRAINT DF_PollDefinitions_Description DEFAULT N'',
            CreatedBy nvarchar(160) NOT NULL,
            CreatedAt datetime2(3) NOT NULL,
            Deadline datetime2(3) NULL,
            IsClosed bit NOT NULL,
            CONSTRAINT PK_PollDefinitions PRIMARY KEY CLUSTERED (BuildingId, Id),
            CONSTRAINT FK_PollDefinitions_Buildings FOREIGN KEY (BuildingId)
                REFERENCES dbo.Buildings(Id) ON DELETE CASCADE
        );
        CREATE INDEX IX_PollDefinitions_Building_CreatedAt
            ON dbo.PollDefinitions(BuildingId, CreatedAt DESC, Id DESC);
    END;

    IF OBJECT_ID(N'dbo.PollChoiceOptions', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.PollChoiceOptions
        (
            BuildingId nvarchar(64) NOT NULL,
            PollId nvarchar(128) NOT NULL,
            Id nvarchar(128) NOT NULL,
            Text nvarchar(200) NOT NULL,
            SortOrder int NOT NULL,
            CONSTRAINT PK_PollChoiceOptions PRIMARY KEY CLUSTERED (BuildingId, PollId, Id),
            CONSTRAINT FK_PollChoiceOptions_PollDefinitions FOREIGN KEY (BuildingId, PollId)
                REFERENCES dbo.PollDefinitions(BuildingId, Id) ON DELETE CASCADE
        );
        CREATE INDEX IX_PollChoiceOptions_Order
            ON dbo.PollChoiceOptions(BuildingId, PollId, SortOrder);
    END;

    IF COL_LENGTH(N'dbo.BackupJobs', N'MetadataJson') IS NULL
        ALTER TABLE dbo.BackupJobs ADD MetadataJson nvarchar(max) NULL;

    IF OBJECT_ID(N'dbo.MediaDevices', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.MediaDevices
        (
            MediaDeviceId uniqueidentifier NOT NULL CONSTRAINT PK_MediaDevices PRIMARY KEY,
            BuildingId nvarchar(64) NOT NULL,
            Name nvarchar(160) NOT NULL,
            HostAddress nvarchar(255) NOT NULL,
            Port int NOT NULL,
            Brand nvarchar(80) NOT NULL,
            Username nvarchar(160) NOT NULL,
            IsActive bit NOT NULL,
            CreatedAtUtc datetime2(3) NOT NULL,
            UpdatedAtUtc datetime2(3) NULL,
            CONSTRAINT FK_MediaDevices_Buildings FOREIGN KEY(BuildingId)
                REFERENCES dbo.Buildings(Id)
        );
        CREATE UNIQUE INDEX UQ_MediaDevices_Building_Host_Port
            ON dbo.MediaDevices(BuildingId, HostAddress, Port);
    END;

    IF OBJECT_ID(N'dbo.MediaDeviceChannels', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.MediaDeviceChannels
        (
            ChannelId uniqueidentifier NOT NULL CONSTRAINT PK_MediaDeviceChannels PRIMARY KEY,
            MediaDeviceId uniqueidentifier NOT NULL,
            BuildingId nvarchar(64) NOT NULL,
            Name nvarchar(160) NOT NULL,
            ChannelNumber int NOT NULL,
            RtspPath nvarchar(500) NOT NULL,
            IsActive bit NOT NULL,
            CreatedAtUtc datetime2(3) NOT NULL,
            UpdatedAtUtc datetime2(3) NULL,
            CONSTRAINT FK_MediaDeviceChannels_Device FOREIGN KEY(MediaDeviceId)
                REFERENCES dbo.MediaDevices(MediaDeviceId) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX UQ_MediaDeviceChannels_Device_Channel
            ON dbo.MediaDeviceChannels(MediaDeviceId, ChannelNumber);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.QrCapabilities')
                   AND name = N'IX_QrCapabilities_Target_Expiry')
        CREATE INDEX IX_QrCapabilities_Target_Expiry
            ON dbo.QrCapabilities(BuildingId, ApartmentId, ExpiresAtUtc);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.QrCapabilityUses')
                   AND name = N'IX_QrCapabilityUses_Capability_UsedAt')
        CREATE INDEX IX_QrCapabilityUses_Capability_UsedAt
            ON dbo.QrCapabilityUses(CapabilityId, UsedAtUtc);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase22_TargetPollDefinitions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120010000_Phase22_TargetPollDefinitions', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase56_ResidentPhoneCorrectionRequests'
)
BEGIN
    CREATE TABLE [PersonPhoneChangeRequests] (
        [RequestId] uniqueidentifier NOT NULL,
        [PersonId] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [PreviousPhone] nvarchar(32) NOT NULL,
        [RequestedPhone] nvarchar(32) NOT NULL,
        [Status] tinyint NOT NULL DEFAULT CAST(0 AS tinyint),
        [RequestedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ReviewedByUserId] nvarchar(128) NULL,
        [ReviewedAtUtc] datetime2(3) NULL,
        [ReviewReason] nvarchar(500) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_PersonPhoneChangeRequests] PRIMARY KEY ([RequestId]),
        CONSTRAINT [CK_PersonPhoneChangeRequests_Status] CHECK ([Status] IN (0,1,2)),
        CONSTRAINT [CK_PersonPhoneChangeRequests_Review] CHECK ((([Status] = 0 AND [ReviewedAtUtc] IS NULL AND [ReviewedByUserId] IS NULL AND [ReviewReason] IS NULL) OR ([Status] IN (1,2) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByUserId] IS NOT NULL AND [ReviewReason] IS NOT NULL AND LEN(LTRIM(RTRIM([ReviewReason]))) > 0))),
        CONSTRAINT [FK_PersonPhoneChangeRequests_Persons_PersonId] FOREIGN KEY ([PersonId]) REFERENCES [Persons] ([PersonId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase56_ResidentPhoneCorrectionRequests'
)
BEGIN
    CREATE INDEX [IX_PersonPhoneChangeRequests_Queue] ON [PersonPhoneChangeRequests] ([Status], [BuildingId], [RequestedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase56_ResidentPhoneCorrectionRequests'
)
BEGIN
    CREATE INDEX [IX_PersonPhoneChangeRequests_Person_Status] ON [PersonPhoneChangeRequests] ([PersonId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120010000_Phase56_ResidentPhoneCorrectionRequests'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120010000_Phase56_ResidentPhoneCorrectionRequests', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120020536_Phase27_UserPreferencesModelMapping'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120020536_Phase27_UserPreferencesModelMapping', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120021802_Phase28_AuditAndSettingsDefaults'
)
BEGIN
    IF OBJECT_ID(N'dbo.AuditEvents', N'U') IS NOT NULL
       AND COL_LENGTH(N'dbo.AuditEvents', N'Outcome') IS NOT NULL
       AND NOT EXISTS
       (
           SELECT 1
           FROM sys.default_constraints dc
           INNER JOIN sys.columns c
               ON c.object_id = dc.parent_object_id
              AND c.column_id = dc.parent_column_id
           WHERE dc.parent_object_id = OBJECT_ID(N'dbo.AuditEvents')
             AND c.name = N'Outcome'
       )
    BEGIN
        ALTER TABLE dbo.AuditEvents
            ADD CONSTRAINT DF_AuditEvents_Outcome_Phase28 DEFAULT (0) FOR Outcome;
    END;

    IF OBJECT_ID(N'dbo.GlobalApplicationSettings', N'U') IS NOT NULL
       AND COL_LENGTH(N'dbo.GlobalApplicationSettings', N'SessionTimeoutDays') IS NOT NULL
       AND NOT EXISTS
       (
           SELECT 1
           FROM sys.default_constraints dc
           INNER JOIN sys.columns c
               ON c.object_id = dc.parent_object_id
              AND c.column_id = dc.parent_column_id
           WHERE dc.parent_object_id = OBJECT_ID(N'dbo.GlobalApplicationSettings')
             AND c.name = N'SessionTimeoutDays'
       )
    BEGIN
        ALTER TABLE dbo.GlobalApplicationSettings
            ADD CONSTRAINT DF_GlobalApplicationSettings_SessionTimeoutDays_Phase28
            DEFAULT (7) FOR SessionTimeoutDays;
    END;

    IF OBJECT_ID(N'dbo.GlobalApplicationSettings', N'U') IS NOT NULL
       AND COL_LENGTH(N'dbo.GlobalApplicationSettings', N'MaxPinAttempts') IS NOT NULL
       AND NOT EXISTS
       (
           SELECT 1
           FROM sys.default_constraints dc
           INNER JOIN sys.columns c
               ON c.object_id = dc.parent_object_id
              AND c.column_id = dc.parent_column_id
           WHERE dc.parent_object_id = OBJECT_ID(N'dbo.GlobalApplicationSettings')
             AND c.name = N'MaxPinAttempts'
       )
    BEGIN
        ALTER TABLE dbo.GlobalApplicationSettings
            ADD CONSTRAINT DF_GlobalApplicationSettings_MaxPinAttempts_Phase28
            DEFAULT (5) FOR MaxPinAttempts;
    END;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120021802_Phase28_AuditAndSettingsDefaults'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120021802_Phase28_AuditAndSettingsDefaults', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120024002_Phase29_AuditLogSortIndex'
)
BEGIN
    DROP INDEX [IX_AuditEvents_OccurredAt] ON [AuditEvents];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120024002_Phase29_AuditLogSortIndex'
)
BEGIN
    CREATE INDEX [IX_AuditEvents_OccurredAt] ON [AuditEvents] ([OccurredAtUtc] DESC, [AuditEventId] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120024002_Phase29_AuditLogSortIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120024002_Phase29_AuditLogSortIndex', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120110000_Phase22_MonthlyInvoiceIssuance'
)
BEGIN
    CREATE TABLE [InvoiceIssues] (
        [InvoiceSerial] bigint NOT NULL IDENTITY,
        [BuildingId] nvarchar(64) NOT NULL,
        [ApartmentId] nvarchar(64) NOT NULL,
        [MonthKey] char(7) NOT NULL,
        [InvoiceNo] nvarchar(160) NULL,
        [IssuedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [SnapshotJson] nvarchar(max) NULL,
        CONSTRAINT [PK_InvoiceIssues] PRIMARY KEY ([InvoiceSerial]),
        CONSTRAINT [CK_InvoiceIssues_MonthKey] CHECK ([MonthKey] LIKE '[0-9][0-9][0-9][0-9]-[01][0-9]' AND SUBSTRING([MonthKey],6,2) BETWEEN '01' AND '12'),
        CONSTRAINT [FK_InvoiceIssues_Apartments_BuildingId_ApartmentId] FOREIGN KEY ([BuildingId], [ApartmentId]) REFERENCES [Apartments] ([BuildingId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120110000_Phase22_MonthlyInvoiceIssuance'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_InvoiceIssues_Apartment_Month] ON [InvoiceIssues] ([BuildingId], [ApartmentId], [MonthKey]) WHERE [BuildingId] IS NOT NULL AND [ApartmentId] IS NOT NULL AND [MonthKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120110000_Phase22_MonthlyInvoiceIssuance'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_InvoiceIssues_Number] ON [InvoiceIssues] ([InvoiceNo]) WHERE [InvoiceNo] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120110000_Phase22_MonthlyInvoiceIssuance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120110000_Phase22_MonthlyInvoiceIssuance', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120120000_Phase23_SavedWhatsAppTemplates'
)
BEGIN
    CREATE TABLE [SavedWhatsAppTemplates] (
        [Id] uniqueidentifier NOT NULL,
        [BuildingId] nvarchar(64) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Message] nvarchar(4000) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [CreatedByUid] nvarchar(128) NULL,
        CONSTRAINT [PK_SavedWhatsAppTemplates] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_SavedWhatsAppTemplates_Name] CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120120000_Phase23_SavedWhatsAppTemplates'
)
BEGIN
    CREATE INDEX [IX_SavedWhatsAppTemplates_Building_Active_Name] ON [SavedWhatsAppTemplates] ([BuildingId], [IsActive], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120120000_Phase23_SavedWhatsAppTemplates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120120000_Phase23_SavedWhatsAppTemplates', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    CREATE TABLE [Languages] (
        [CultureCode] nvarchar(20) NOT NULL,
        [EnglishName] nvarchar(100) NOT NULL,
        [NativeName] nvarchar(100) NOT NULL,
        [Direction] nvarchar(12) NOT NULL,
        [FallbackCulture] nvarchar(20) NULL,
        [Flag] nvarchar(8) NULL,
        [IsEnabled] bit NOT NULL,
        [IsDefault] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [UpdatedBy] nvarchar(128) NULL,
        CONSTRAINT [PK_Languages] PRIMARY KEY ([CultureCode])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    CREATE TABLE [TranslationEntries] (
        [Key] nvarchar(200) NOT NULL,
        [Category] nvarchar(40) NOT NULL,
        [SourceGroup] nvarchar(160) NOT NULL,
        [Description] nvarchar(500) NULL,
        [IsArchived] bit NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [UpdatedBy] nvarchar(128) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_TranslationEntries] PRIMARY KEY ([Key])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    CREATE TABLE [TranslationValues] (
        [Key] nvarchar(200) NOT NULL,
        [CultureCode] nvarchar(20) NOT NULL,
        [Value] nvarchar(4000) NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [UpdatedBy] nvarchar(128) NULL,
        CONSTRAINT [PK_TranslationValues] PRIMARY KEY ([Key], [CultureCode]),
        CONSTRAINT [FK_TranslationValues_TranslationEntries_Key] FOREIGN KEY ([Key]) REFERENCES [TranslationEntries] ([Key]) ON DELETE CASCADE,
        CONSTRAINT [FK_TranslationValues_Languages_CultureCode] FOREIGN KEY ([CultureCode]) REFERENCES [Languages] ([CultureCode]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    CREATE INDEX [IX_TranslationValues_CultureCode] ON [TranslationValues] ([CultureCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    CREATE INDEX [IX_TranslationEntries_Category_SourceGroup] ON [TranslationEntries] ([Category], [SourceGroup]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    INSERT INTO Languages (CultureCode,EnglishName,NativeName,Direction,FallbackCulture,Flag,IsEnabled,IsDefault,SortOrder,UpdatedAtUtc) VALUES ('ar','Arabic','العربية','RTL',NULL,N'🇪🇬',1,1,1,SYSUTCDATETIME()),('en','English','English','LTR','ar',N'🇬🇧',1,0,2,SYSUTCDATETIME()),('fr','French','Français','LTR','en',N'🇫🇷',1,0,3,SYSUTCDATETIME()),('de','German','Deutsch','LTR','en',N'🇩🇪',1,0,4,SYSUTCDATETIME());
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120130000_Phase24_DynamicLocalization'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120130000_Phase24_DynamicLocalization', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120140000_Phase25_LegacyPermissionCatalogCompatibility'
)
BEGIN
    DECLARE @PermissionMap TABLE (LegacyKey nvarchar(128) NOT NULL, CurrentKey nvarchar(128) NOT NULL);
    INSERT INTO @PermissionMap (LegacyKey, CurrentKey) VALUES
        (N'expenses.manage', N'expense.read'),
        (N'expenses.manage', N'expense.post'),
        (N'expenses.manage', N'expense.reverse'),
        (N'revenues.manage', N'revenue.read'),
        (N'revenues.manage', N'revenue.post'),
        (N'revenues.manage', N'revenue.reverse'),
        (N'wallet.manage', N'wallet.read'),
        (N'wallet.manage', N'deposit.read'),
        (N'wallet.manage', N'deposit.confirm'),
        (N'wallet.manage', N'deposit.cancel'),
        (N'wallet.manage', N'deposit.update'),
        (N'wallet.manage', N'wallet.adjust'),
        (N'whatsapp.use', N'integration.whatsapp.send'),
        (N'whatsapp.use', N'integration.whatsapp.configure');

    INSERT INTO dbo.RolePermissions (RoleKey, PermissionKey, Effect)
    SELECT legacy.RoleKey, mapping.CurrentKey, legacy.Effect
    FROM dbo.RolePermissions AS legacy
    INNER JOIN @PermissionMap AS mapping ON mapping.LegacyKey = legacy.PermissionKey
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.RolePermissions AS currentGrant
        WHERE currentGrant.RoleKey = legacy.RoleKey
          AND currentGrant.PermissionKey = mapping.CurrentKey
    );

    -- These code-owned system permissions were introduced after some SuperAdmin
    -- accounts were provisioned; add only missing grants and never override denies.
    INSERT INTO dbo.RolePermissions (RoleKey, PermissionKey, Effect)
    SELECT N'superadmin', permissions.PermissionKey, CONVERT(tinyint, 1)
    FROM (VALUES
        (N'categories.manage'),
        (N'deposit.update'),
        (N'integration.whatsapp.send')
    ) AS permissions(PermissionKey)
    WHERE EXISTS (
        SELECT 1 FROM dbo.RoleDefinitions
        WHERE RoleKey = N'superadmin' AND IsActive = 1
    )
    AND NOT EXISTS (
        SELECT 1 FROM dbo.RolePermissions existing
        WHERE existing.RoleKey = N'superadmin'
          AND existing.PermissionKey = permissions.PermissionKey
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120140000_Phase25_LegacyPermissionCatalogCompatibility'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120140000_Phase25_LegacyPermissionCatalogCompatibility', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120140000_Phase25_PollEligibilityUniqueness'
)
BEGIN
    IF OBJECT_ID(N'dbo.PollEligibility', N'U') IS NULL
        THROW 52400, 'PollEligibility table is missing; apply Phase09 first.', 1;
    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.PollEligibility')
          AND name = N'UX_PollEligibility_Subject'
    )
    BEGIN
        IF EXISTS
        (
            SELECT BuildingId, PollId, SubjectReference
            FROM dbo.PollEligibility
            GROUP BY BuildingId, PollId, SubjectReference
            HAVING COUNT_BIG(*) > 1
        )
            THROW 52401, 'Duplicate poll eligibility subjects must be reviewed before applying this migration.', 1;

        CREATE UNIQUE INDEX UX_PollEligibility_Subject
            ON dbo.PollEligibility(BuildingId, PollId, SubjectReference);
    END;

    IF OBJECT_ID(N'dbo.PollBallots', N'U') IS NULL
        THROW 52402, 'PollBallots table is missing; apply Phase09 first.', 1;
    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.PollBallots')
          AND name = N'IX_PollBallots_Building_Poll_CastAt'
    )
        CREATE INDEX IX_PollBallots_Building_Poll_CastAt
            ON dbo.PollBallots(BuildingId, PollId, CastAtUtc);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120140000_Phase25_PollEligibilityUniqueness'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120140000_Phase25_PollEligibilityUniqueness', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120150000_Phase26_PresenceSessionStatusDefault'
)
BEGIN
    IF OBJECT_ID(N'dbo.PresenceSessions', N'U') IS NOT NULL
       AND NOT EXISTS (
           SELECT 1
           FROM sys.default_constraints AS dc
           INNER JOIN sys.columns AS c
               ON c.object_id = dc.parent_object_id
              AND c.column_id = dc.parent_column_id
           WHERE dc.parent_object_id = OBJECT_ID(N'dbo.PresenceSessions')
             AND c.name = N'Status'
       )
    BEGIN
        ALTER TABLE dbo.PresenceSessions
            ADD CONSTRAINT DF_PresenceSessions_Status_Phase26 DEFAULT (0) FOR Status;
    END;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120150000_Phase26_PresenceSessionStatusDefault'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120150000_Phase26_PresenceSessionStatusDefault', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120160000_Phase30_ArabicLanguageSeedEncodingFix'
)
BEGIN
    UPDATE dbo.Languages
    SET NativeName =
        NCHAR(1575) + NCHAR(1604) + NCHAR(1593) + NCHAR(1585) +
        NCHAR(1576) + NCHAR(1610) + NCHAR(1577)
    WHERE CultureCode = N'ar';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120160000_Phase30_ArabicLanguageSeedEncodingFix'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120160000_Phase30_ArabicLanguageSeedEncodingFix', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121202952_Phase30_PresenceSessionStartedAtNullable'
)
BEGIN
    DECLARE @var72 nvarchar(max);
    SELECT @var72 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[PresenceSessions]') AND [c].[name] = N'StartedAtUtc');
    IF @var72 IS NOT NULL EXEC(N'ALTER TABLE [PresenceSessions] DROP CONSTRAINT ' + @var72 + ';');
    ALTER TABLE [PresenceSessions] ALTER COLUMN [StartedAtUtc] datetime2(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121202952_Phase30_PresenceSessionStartedAtNullable'
)
BEGIN
    DECLARE @var73 nvarchar(max);
    SELECT @var73 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AuditEvents]') AND [c].[name] = N'Outcome');
    IF @var73 IS NOT NULL EXEC(N'ALTER TABLE [AuditEvents] DROP CONSTRAINT ' + @var73 + ';');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121202952_Phase30_PresenceSessionStartedAtNullable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261121202952_Phase30_PresenceSessionStartedAtNullable', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [SubscriptionPlans] (
        [PlanId] uniqueidentifier NOT NULL,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [CurrencyCode] nvarchar(3) NOT NULL,
        [MonthlyPrice] decimal(18,2) NOT NULL,
        [AnnualPrice] decimal(18,2) NOT NULL,
        [MaxBuildings] int NULL,
        [MaxUsers] int NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_SubscriptionPlans] PRIMARY KEY ([PlanId]),
        CONSTRAINT [CK_SubscriptionPlans_Pricing] CHECK ([MonthlyPrice] >= 0 AND [AnnualPrice] >= 0 AND LEN([CurrencyCode]) = 3 AND ([MaxBuildings] IS NULL OR [MaxBuildings] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [Tenants] (
        [TenantId] uniqueidentifier NOT NULL,
        [TenantKey] nvarchar(64) NOT NULL,
        [Name] nvarchar(160) NOT NULL,
        [Status] tinyint NOT NULL,
        [IsDemo] bit NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Tenants] PRIMARY KEY ([TenantId]),
        CONSTRAINT [CK_Tenants_Key] CHECK (LEN(LTRIM(RTRIM([TenantKey]))) > 0 AND LEN(LTRIM(RTRIM([Name]))) > 0)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [PlanFeatures] (
        [PlanFeatureId] uniqueidentifier NOT NULL,
        [PlanId] uniqueidentifier NOT NULL,
        [FeatureKey] nvarchar(100) NOT NULL,
        [IsEnabled] bit NOT NULL,
        [LimitValue] int NULL,
        [ConfigurationJson] nvarchar(4000) NULL,
        CONSTRAINT [PK_PlanFeatures] PRIMARY KEY ([PlanFeatureId]),
        CONSTRAINT [CK_PlanFeatures_Limit] CHECK ([LimitValue] IS NULL OR [LimitValue] >= 0),
        CONSTRAINT [FK_PlanFeatures_SubscriptionPlans_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [SubscriptionPlans] ([PlanId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [Subscriptions] (
        [SubscriptionId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [PlanId] uniqueidentifier NOT NULL,
        [BillingCycle] tinyint NOT NULL,
        [Status] tinyint NOT NULL,
        [PriceAmount] decimal(18,2) NOT NULL,
        [CurrencyCode] nvarchar(3) NOT NULL,
        [StartedAtUtc] datetime2(3) NOT NULL,
        [CurrentPeriodStartUtc] datetime2(3) NOT NULL,
        [CurrentPeriodEndUtc] datetime2(3) NOT NULL,
        [TrialStartedAtUtc] datetime2(3) NULL,
        [TrialEndsAtUtc] datetime2(3) NULL,
        [GraceEndsAtUtc] datetime2(3) NULL,
        [CancelledAtUtc] datetime2(3) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Subscriptions] PRIMARY KEY ([SubscriptionId]),
        CONSTRAINT [UQ_Subscriptions_Id_Tenant] UNIQUE ([SubscriptionId], [TenantId]),
        CONSTRAINT [CK_Subscriptions_Term] CHECK ([PriceAmount] >= 0 AND LEN([CurrencyCode]) = 3 AND [CurrentPeriodEndUtc] > [CurrentPeriodStartUtc] AND ([TrialEndsAtUtc] IS NULL OR [TrialStartedAtUtc] IS NOT NULL AND [TrialEndsAtUtc] > [TrialStartedAtUtc])),
        CONSTRAINT [FK_Subscriptions_SubscriptionPlans_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [SubscriptionPlans] ([PlanId]),
        CONSTRAINT [FK_Subscriptions_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [TenantAuditEvents] (
        [TenantAuditEventId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [ActorAccountId] uniqueidentifier NULL,
        [OccurredAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [EventType] nvarchar(120) NOT NULL,
        [ResourceType] nvarchar(100) NULL,
        [ResourceReference] nvarchar(200) NULL,
        [CorrelationId] nvarchar(128) NULL,
        [SafeDetailsJson] nvarchar(4000) NULL,
        CONSTRAINT [PK_TenantAuditEvents] PRIMARY KEY ([TenantAuditEventId]),
        CONSTRAINT [FK_TenantAuditEvents_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId]),
        CONSTRAINT [FK_TenantAuditEvents_UserAccounts_ActorAccountId] FOREIGN KEY ([ActorAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [TenantMemberships] (
        [MembershipId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [Role] tinyint NOT NULL,
        [Status] tinyint NOT NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [JoinedAtUtc] datetime2(3) NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_TenantMemberships] PRIMARY KEY ([MembershipId]),
        CONSTRAINT [CK_TenantMemberships_Revocation] CHECK ((([Status] = 3 AND [RevokedAtUtc] IS NOT NULL) OR ([Status] <> 3 AND [RevokedAtUtc] IS NULL))),
        CONSTRAINT [FK_TenantMemberships_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId]),
        CONSTRAINT [FK_TenantMemberships_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [Licenses] (
        [LicenseId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [SubscriptionId] uniqueidentifier NOT NULL,
        [LicenseCode] nvarchar(64) NOT NULL,
        [Status] tinyint NOT NULL,
        [IssuedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ValidFromUtc] datetime2(3) NOT NULL,
        [ValidUntilUtc] datetime2(3) NOT NULL,
        [LastValidatedAtUtc] datetime2(3) NULL,
        [RevokedAtUtc] datetime2(3) NULL,
        [RevocationReason] nvarchar(500) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_Licenses] PRIMARY KEY ([LicenseId]),
        CONSTRAINT [CK_Licenses_Term] CHECK ([ValidUntilUtc] > [ValidFromUtc]),
        CONSTRAINT [FK_Licenses_Subscriptions_SubscriptionId_TenantId] FOREIGN KEY ([SubscriptionId], [TenantId]) REFERENCES [Subscriptions] ([SubscriptionId], [TenantId]),
        CONSTRAINT [FK_Licenses_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [ManualPayments] (
        [PaymentId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [SubscriptionId] uniqueidentifier NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CurrencyCode] nvarchar(3) NOT NULL,
        [Method] tinyint NOT NULL,
        [Status] tinyint NOT NULL,
        [ExternalReference] nvarchar(160) NULL,
        [SubmittedAtUtc] datetime2(3) NOT NULL,
        [ReviewedAtUtc] datetime2(3) NULL,
        [ReviewedByAccountId] uniqueidentifier NULL,
        [ReviewNotes] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ManualPayments] PRIMARY KEY ([PaymentId]),
        CONSTRAINT [CK_ManualPayments_Amount] CHECK ([Amount] > 0 AND LEN([CurrencyCode]) = 3 AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))),
        CONSTRAINT [FK_ManualPayments_Subscriptions_SubscriptionId_TenantId] FOREIGN KEY ([SubscriptionId], [TenantId]) REFERENCES [Subscriptions] ([SubscriptionId], [TenantId]),
        CONSTRAINT [FK_ManualPayments_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId]),
        CONSTRAINT [FK_ManualPayments_UserAccounts_ReviewedByAccountId] FOREIGN KEY ([ReviewedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE TABLE [PaymentProofs] (
        [PaymentProofId] uniqueidentifier NOT NULL,
        [PaymentId] uniqueidentifier NOT NULL,
        [StorageKey] nvarchar(500) NOT NULL,
        [OriginalFileName] nvarchar(255) NOT NULL,
        [ContentType] nvarchar(120) NOT NULL,
        [LengthBytes] bigint NOT NULL,
        [Sha256] nvarchar(64) NOT NULL,
        [UploadedAtUtc] datetime2(3) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UploadedByAccountId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_PaymentProofs] PRIMARY KEY ([PaymentProofId]),
        CONSTRAINT [CK_PaymentProofs_Metadata] CHECK ([LengthBytes] > 0 AND LEN([Sha256]) = 64),
        CONSTRAINT [FK_PaymentProofs_ManualPayments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [ManualPayments] ([PaymentId]),
        CONSTRAINT [FK_PaymentProofs_UserAccounts_UploadedByAccountId] FOREIGN KEY ([UploadedByAccountId]) REFERENCES [UserAccounts] ([AccountId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_Licenses_SubscriptionId_TenantId] ON [Licenses] ([SubscriptionId], [TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_Licenses_Tenant_Status_Expiry] ON [Licenses] ([TenantId], [Status], [ValidUntilUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Licenses_LicenseCode] ON [Licenses] ([LicenseCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_ManualPayments_ExternalReference] ON [ManualPayments] ([ExternalReference]) WHERE [ExternalReference] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_ManualPayments_ReviewedByAccountId] ON [ManualPayments] ([ReviewedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_ManualPayments_SubscriptionId_TenantId] ON [ManualPayments] ([SubscriptionId], [TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_ManualPayments_Tenant_Status_Submitted] ON [ManualPayments] ([TenantId], [Status], [SubmittedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_ManualPayments_Tenant_ExternalReference] ON [ManualPayments] ([TenantId], [ExternalReference]) WHERE [ExternalReference] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentProofs_Payment] ON [PaymentProofs] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_PaymentProofs_UploadedByAccountId] ON [PaymentProofs] ([UploadedByAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_PlanFeatures_Plan_Feature] ON [PlanFeatures] ([PlanId], [FeatureKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_SubscriptionPlans_Active_Sort] ON [SubscriptionPlans] ([IsActive], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_SubscriptionPlans_Code] ON [SubscriptionPlans] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_Subscriptions_PlanId] ON [Subscriptions] ([PlanId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_Subscriptions_Tenant_Status_End] ON [Subscriptions] ([TenantId], [Status], [CurrentPeriodEndUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Subscriptions_Tenant_Open] ON [Subscriptions] ([TenantId]) WHERE [Status] IN (0, 1, 2, 3)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_TenantAuditEvents_ActorAccountId] ON [TenantAuditEvents] ([ActorAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_TenantAuditEvents_Tenant_Occurred] ON [TenantAuditEvents] ([TenantId], [OccurredAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_TenantMemberships_Account_Status] ON [TenantMemberships] ([AccountId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_TenantMemberships_Tenant_Account] ON [TenantMemberships] ([TenantId], [AccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE INDEX [IX_Tenants_Status_Demo] ON [Tenants] ([Status], [IsDemo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Tenants_TenantKey] ON [Tenants] ([TenantKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123191724_SaasPlatformFoundation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123191724_SaasPlatformFoundation', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123194943_AddBuildingTenantOwnership'
)
BEGIN
    ALTER TABLE [Buildings] ADD [TenantId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123194943_AddBuildingTenantOwnership'
)
BEGIN
    CREATE INDEX [IX_Buildings_TenantId] ON [Buildings] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123194943_AddBuildingTenantOwnership'
)
BEGIN
    ALTER TABLE [Buildings] ADD CONSTRAINT [FK_Buildings_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123194943_AddBuildingTenantOwnership'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123194943_AddBuildingTenantOwnership', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123201527_SaasManualPaymentBillingCycle'
)
BEGIN
    ALTER TABLE [ManualPayments] ADD [RequestedBillingCycle] tinyint NOT NULL DEFAULT CAST(1 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123201527_SaasManualPaymentBillingCycle'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123201527_SaasManualPaymentBillingCycle', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123201617_SaasPendingPaymentUniqueness'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_ManualPayments_Subscription_Pending] ON [ManualPayments] ([SubscriptionId]) WHERE [Status] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123201617_SaasPendingPaymentUniqueness'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123201617_SaasPendingPaymentUniqueness', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123202805_SaasPaymentBillingCycleConstraint'
)
BEGIN
    ALTER TABLE [ManualPayments] DROP CONSTRAINT [CK_ManualPayments_Amount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123202805_SaasPaymentBillingCycleConstraint'
)
BEGIN
    EXEC(N'ALTER TABLE [ManualPayments] ADD CONSTRAINT [CK_ManualPayments_Amount] CHECK ([Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123202805_SaasPaymentBillingCycleConstraint'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123202805_SaasPaymentBillingCycleConstraint', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123203253_SaasUniquePaymentProofPerPayment'
)
BEGIN
    DROP INDEX [IX_PaymentProofs_Payment] ON [PaymentProofs];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123203253_SaasUniquePaymentProofPerPayment'
)
BEGIN
    CREATE UNIQUE INDEX [UX_PaymentProofs_Payment] ON [PaymentProofs] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123203253_SaasUniquePaymentProofPerPayment'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123203253_SaasUniquePaymentProofPerPayment', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    ALTER TABLE [SubscriptionPlans] DROP CONSTRAINT [CK_SubscriptionPlans_Pricing];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    ALTER TABLE [ManualPayments] DROP CONSTRAINT [CK_ManualPayments_Amount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    ALTER TABLE [SubscriptionPlans] ADD [QuarterlyPrice] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    ALTER TABLE [SubscriptionPlans] ADD [SemiAnnualPrice] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [SubscriptionPlans] ADD CONSTRAINT [CK_SubscriptionPlans_Pricing] CHECK ([MonthlyPrice] >= 0 AND [QuarterlyPrice] >= 0 AND [SemiAnnualPrice] >= 0 AND [AnnualPrice] >= 0 AND LEN([CurrencyCode]) = 3 AND ([MaxBuildings] IS NULL OR [MaxBuildings] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [ManualPayments] ADD CONSTRAINT [CK_ManualPayments_Amount] CHECK ([Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2,3,4) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125002010_SaasQuarterlySemiAnnualBilling', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
)
BEGIN
    CREATE TABLE [DemoRequests] (
        [DemoRequestId] uniqueidentifier NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Organization] nvarchar(160) NOT NULL,
        [Email] nvarchar(254) NOT NULL,
        [Phone] nvarchar(32) NULL,
        [BuildingCountRange] nvarchar(32) NULL,
        [Message] nvarchar(1000) NULL,
        [Status] tinyint NOT NULL,
        [SubmittedAtUtc] datetime2(3) NOT NULL,
        [PrivacyConsentAtUtc] datetime2(3) NOT NULL,
        [UpdatedAtUtc] datetime2(3) NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_DemoRequests] PRIMARY KEY ([DemoRequestId]),
        CONSTRAINT [CK_DemoRequests_RequiredText] CHECK (LEN(LTRIM(RTRIM([Name]))) > 0 AND LEN(LTRIM(RTRIM([Organization]))) > 0 AND LEN(LTRIM(RTRIM([Email]))) > 0 AND [Status] IN (0,1,2,3,4))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
)
BEGIN
    CREATE INDEX [IX_DemoRequests_Email] ON [DemoRequests] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
)
BEGIN
    CREATE INDEX [IX_DemoRequests_Status_Submitted] ON [DemoRequests] ([Status], [SubmittedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125034603_AddSaasDemoRequests', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126101500_AddDepositReversePermission'
)
BEGIN
    INSERT INTO dbo.RolePermissions (RoleKey, PermissionKey, Effect)
    SELECT legacy.RoleKey, N'deposit.reverse', legacy.Effect
    FROM dbo.RolePermissions AS legacy
    WHERE legacy.PermissionKey = N'wallet.manage'
      AND NOT EXISTS (
          SELECT 1 FROM dbo.RolePermissions AS currentGrant
          WHERE currentGrant.RoleKey = legacy.RoleKey
            AND currentGrant.PermissionKey = N'deposit.reverse'
      );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126101500_AddDepositReversePermission'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126101500_AddDepositReversePermission', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127150000_AddMobileApiSessionStorage'
)
BEGIN
    IF OBJECT_ID(N'dbo.MobileRefreshSessions', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.MobileRefreshSessions
        (
            SessionId uniqueidentifier NOT NULL CONSTRAINT PK_MobileRefreshSessions PRIMARY KEY,
            AccountId nvarchar(64) NOT NULL,
            DeviceId nvarchar(200) NOT NULL,
            TokenHash varbinary(32) NOT NULL,
            CreatedAtUtc datetime2(0) NOT NULL,
            ExpiresAtUtc datetime2(0) NOT NULL,
            RevokedAtUtc datetime2(0) NULL,
            BuildingId nvarchar(64) NULL,
            ApartmentId nvarchar(64) NULL,
            Role nvarchar(40) NOT NULL,
            SecurityStamp nvarchar(128) NOT NULL,
            Email nvarchar(256) NOT NULL,
            DisplayName nvarchar(200) NOT NULL,
            TenantId uniqueidentifier NULL,
            PermissionsJson nvarchar(max) NOT NULL,
            MfaVerifiedAtUtc datetime2(0) NULL
        );
    END;

    IF COL_LENGTH(N'dbo.MobileRefreshSessions', N'MfaVerifiedAtUtc') IS NULL
        ALTER TABLE dbo.MobileRefreshSessions ADD MfaVerifiedAtUtc datetime2(0) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileRefreshSessions') AND name = N'UX_MobileRefreshSessions_TokenHash')
        CREATE UNIQUE INDEX UX_MobileRefreshSessions_TokenHash ON dbo.MobileRefreshSessions(TokenHash);
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileRefreshSessions') AND name = N'IX_MobileRefreshSessions_Account_Active')
        CREATE INDEX IX_MobileRefreshSessions_Account_Active ON dbo.MobileRefreshSessions(AccountId, RevokedAtUtc, ExpiresAtUtc);

    IF OBJECT_ID(N'dbo.MobileMfaChallenges', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.MobileMfaChallenges
        (
            ChallengeId uniqueidentifier NOT NULL CONSTRAINT PK_MobileMfaChallenges PRIMARY KEY,
            TokenHash varbinary(32) NOT NULL,
            AccountId nvarchar(64) NOT NULL,
            DeviceId nvarchar(200) NOT NULL,
            Role nvarchar(40) NOT NULL,
            SecurityStamp nvarchar(128) NOT NULL,
            Email nvarchar(256) NOT NULL,
            DisplayName nvarchar(200) NOT NULL,
            BuildingId nvarchar(64) NOT NULL,
            ApartmentId nvarchar(64) NULL,
            TenantId uniqueidentifier NULL,
            PermissionsJson nvarchar(max) NOT NULL,
            CreatedAtUtc datetime2(0) NOT NULL,
            ExpiresAtUtc datetime2(0) NOT NULL,
            Attempts tinyint NOT NULL CONSTRAINT DF_MobileMfaChallenges_Attempts DEFAULT (0),
            ConsumedAtUtc datetime2(0) NULL
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileMfaChallenges') AND name = N'UX_MobileMfaChallenges_TokenHash')
        CREATE UNIQUE INDEX UX_MobileMfaChallenges_TokenHash ON dbo.MobileMfaChallenges(TokenHash);
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileMfaChallenges') AND name = N'IX_MobileMfaChallenges_Account_Active')
        CREATE INDEX IX_MobileMfaChallenges_Account_Active ON dbo.MobileMfaChallenges(AccountId, ConsumedAtUtc, ExpiresAtUtc);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127150000_AddMobileApiSessionStorage'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127150000_AddMobileApiSessionStorage', N'10.0.0');
END;

COMMIT;
GO

