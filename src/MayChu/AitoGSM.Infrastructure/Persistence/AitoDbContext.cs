using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Persistence;

public sealed class AitoDbContext(DbContextOptions<AitoDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<SourceIdentity> SourceIdentities => Set<SourceIdentity>();
    public DbSet<SignalSource> SignalSources => Set<SignalSource>();
    public DbSet<QuantityDefinition> QuantityDefinitions => Set<QuantityDefinition>();
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<SourceMappingVersion> SourceMappingVersions => Set<SourceMappingVersion>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<MonitoringPoint> MonitoringPoints => Set<MonitoringPoint>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<Datalogger> Dataloggers => Set<Datalogger>();
    public DbSet<Collector> Collectors => Set<Collector>();
    public DbSet<StationDeviceAssignment> StationDeviceAssignments => Set<StationDeviceAssignment>();
    public DbSet<PhysicalChannel> PhysicalChannels => Set<PhysicalChannel>();
    public DbSet<PhysicalSensor> PhysicalSensors => Set<PhysicalSensor>();
    public DbSet<MeasurementElement> MeasurementElements => Set<MeasurementElement>();
    public DbSet<InstallationVersion> InstallationVersions => Set<InstallationVersion>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<ProjectGrant> ProjectGrants => Set<ProjectGrant>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<IngestBatchJournal> IngestBatchJournals => Set<IngestBatchJournal>();
    public DbSet<IngestSample> IngestSamples => Set<IngestSample>();
    public DbSet<IngestSampleConflict> IngestSampleConflicts => Set<IngestSampleConflict>();
    public DbSet<IngestOutbox> IngestOutbox => Set<IngestOutbox>();
    public DbSet<ReconciliationRun> ReconciliationRuns => Set<ReconciliationRun>();
    public DbSet<DeviceProfile> DeviceProfiles => Set<DeviceProfile>();
    public DbSet<RawArtifact> RawArtifacts => Set<RawArtifact>();
    public DbSet<CollectorHealth> CollectorHealth => Set<CollectorHealth>();
    public DbSet<EdgeDiagnostic> EdgeDiagnostics => Set<EdgeDiagnostic>();
    public DbSet<UnregisteredDevice> UnregisteredDevices => Set<UnregisteredDevice>();
    public DbSet<SensorProfile> SensorProfiles => Set<SensorProfile>();
    public DbSet<CalibrationVersion> CalibrationVersions => Set<CalibrationVersion>();
    public DbSet<ZeroReadingVersion> ZeroReadings => Set<ZeroReadingVersion>();
    public DbSet<BaselineVersion> Baselines => Set<BaselineVersion>();
    public DbSet<FormulaVersion> Formulas => Set<FormulaVersion>();
    public DbSet<CalculationRun> CalculationRuns => Set<CalculationRun>();
    public DbSet<FormulaWatermark> FormulaWatermarks => Set<FormulaWatermark>();
    public DbSet<RecalcJob> RecalcJobs => Set<RecalcJob>(); // QM-13
    public DbSet<LocalCrs> LocalCrs => Set<LocalCrs>();
    public DbSet<GeometryVersion> GeometryVersions => Set<GeometryVersion>();
    public DbSet<DepthPosition> DepthPositions => Set<DepthPosition>();
    public DbSet<GeoImportBatch> GeoImportBatches => Set<GeoImportBatch>();
    public DbSet<ThresholdRule> ThresholdRules => Set<ThresholdRule>();
    public DbSet<AlarmMeasurementState> AlarmStates => Set<AlarmMeasurementState>();
    public DbSet<LatestValue> LatestValues => Set<LatestValue>();
    public DbSet<DrawingSheet> Drawings => Set<DrawingSheet>();
    public DbSet<DrawingPlacement> DrawingPlacements => Set<DrawingPlacement>();
    public DbSet<MonitoringLine> MonitoringLines => Set<MonitoringLine>();
    public DbSet<SourceFile> SourceFiles => Set<SourceFile>();
    public DbSet<AlarmEvaluation> AlarmEvaluations => Set<AlarmEvaluation>();
    public DbSet<AlarmEpisode> AlarmEpisodes => Set<AlarmEpisode>();
    public DbSet<AlarmTransition> AlarmTransitions => Set<AlarmTransition>();
    public DbSet<AlarmReadReceipt> AlarmReadReceipts => Set<AlarmReadReceipt>();
    public DbSet<AlarmFieldCheck> AlarmFieldChecks => Set<AlarmFieldCheck>();
    public DbSet<ReadingReview> ReadingReviews => Set<ReadingReview>();
    public DbSet<ReportDraft> ReportDrafts => Set<ReportDraft>();
    public DbSet<SetupChange> SetupChanges => Set<SetupChange>();
    public DbSet<AlarmNotification> AlarmNotifications => Set<AlarmNotification>();
    public DbSet<AnalysisRun> AnalysisRuns => Set<AnalysisRun>();
    public DbSet<AnomalyCase> AnomalyCases => Set<AnomalyCase>();
    public DbSet<AnomalyReview> AnomalyReviews => Set<AnomalyReview>();
    public DbSet<AnalysisConclusion> AnalysisConclusions => Set<AnalysisConclusion>();
    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<MaintenanceEvidence> MaintenanceEvidence => Set<MaintenanceEvidence>();
    public DbSet<TrashItem> TrashItems => Set<TrashItem>();
    public DbSet<Gateway> Gateways => Set<Gateway>();
    public DbSet<ToolLead> ToolLeads => Set<ToolLead>();
    public DbSet<ToolUsage> ToolUsage => Set<ToolUsage>();
    public DbSet<EdgeMachine> EdgeMachines => Set<EdgeMachine>();
    public DbSet<EdgeMachineIdentity> EdgeMachineIdentities => Set<EdgeMachineIdentity>();
    public DbSet<TransferDestination> TransferDestinations => Set<TransferDestination>();
    public DbSet<TransferItem> TransferItems => Set<TransferItem>();
    public DbSet<TransferLog> TransferLogs => Set<TransferLog>();
    public DbSet<GatewaySequenceState> GatewaySequences => Set<GatewaySequenceState>();
    public DbSet<StructureProfile> StructureProfiles => Set<StructureProfile>();
    public DbSet<SeriesRole> SeriesRoleSet => Set<SeriesRole>();
    public DbSet<LoadEvent> LoadEvents => Set<LoadEvent>();
    public DbSet<ManualSource> ManualSources => Set<ManualSource>();
    public DbSet<ManualCorrection> ManualCorrections => Set<ManualCorrection>();
    public DbSet<SurveyEpoch> SurveyEpochs => Set<SurveyEpoch>();
    public DbSet<ModelVersion> ModelVersions => Set<ModelVersion>();
    public DbSet<ForecastScenario> ForecastScenarios => Set<ForecastScenario>();
    public DbSet<ForecastRun> ForecastRuns => Set<ForecastRun>();
    public DbSet<ForecastJob> ForecastJobs => Set<ForecastJob>();
    // AitoDam Safety (schema ds, DS_001)
    public DbSet<DamConfig> DamConfigs => Set<DamConfig>();
    public DbSet<Camera> Cameras => Set<Camera>();
    public DbSet<CameraConnection> CameraConnections => Set<CameraConnection>();
    public DbSet<CameraSensorLink> CameraSensorLinks => Set<CameraSensorLink>();
    public DbSet<CameraDiscoverySession> CameraDiscoverySessions => Set<CameraDiscoverySession>();
    public DbSet<CameraConnectionTest> CameraConnectionTests => Set<CameraConnectionTest>();
    public DbSet<CameraEventLink> CameraEventLinks => Set<CameraEventLink>();
    public DbSet<CameraAudit> CameraAudits => Set<CameraAudit>();
    public DbSet<CameraCloudAccount> CameraCloudAccounts => Set<CameraCloudAccount>();
    public DbSet<DsAnalysisRun> DsRuns => Set<DsAnalysisRun>();
    public DbSet<SafetyEvent> SafetyEvents => Set<SafetyEvent>();
    public DbSet<SafetyEventAction> SafetyEventActions => Set<SafetyEventAction>();
    public DbSet<NotifyChannel> NotifyChannels => Set<NotifyChannel>();
    public DbSet<Lead> Leads => Set<Lead>(); // WEB-05: khách liên hệ (crm.lead)
    public DbSet<ThuDen> ThuDens => Set<ThuDen>(); // WEB-06: thư đến từ hộp Gmail (crm.thu_den)
    public DbSet<NotifyDelivery> NotifyDeliveries => Set<NotifyDelivery>();
    public DbSet<DsReport> DsReports => Set<DsReport>();
    public DbSet<FieldLog> FieldLogs => Set<FieldLog>();
    public DbSet<DsAttachment> DsAttachments => Set<DsAttachment>();
    public DbSet<PointAttr> PointAttrs => Set<PointAttr>();
    public DbSet<GcFile> GcFiles => Set<GcFile>();
    public DbSet<GcJob> GcJobs => Set<GcJob>();
    public DbSet<AssistantUsage> AssistantUsage => Set<AssistantUsage>();
    public DbSet<AssistantQuestion> AssistantQuestions => Set<AssistantQuestion>();
    public DbSet<CalibrationCheckRecord> CalibrationChecks => Set<CalibrationCheckRecord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("postgis");
        b.HasPostgresExtension("btree_gist");

        b.Entity<Customer>(e =>
        {
            e.ToTable("customer", "core");
            e.HasKey(x => x.CustomerId);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<Project>(e =>
        {
            e.ToTable("project", "core");
            e.HasKey(x => x.ProjectId);
            e.HasIndex(x => new { x.CustomerId, x.Code }).IsUnique();
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SourceIdentity>(e =>
        {
            e.ToTable("source_identity", "core");
            e.HasKey(x => x.SourceIdentityId);
            e.HasIndex(x => x.SecretHash).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SignalSource>(e =>
        {
            e.ToTable("signal_source", "core", t => t.HasCheckConstraint("ck_signal_source_kind", "kind IN ('VIA_CHANNEL','DIRECT')"));
            e.HasKey(x => x.SignalSourceId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<QuantityDefinition>(e =>
        {
            e.ToTable("quantity_definition", "core");
            e.HasKey(x => x.QuantityId);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne<Unit>().WithMany().HasForeignKey(x => x.CanonicalUnit).OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureDevices(b);
        ConfigureAccess(b);
        ConfigureForecast(b);
        ConfigureDamSafe(b);
        ConfigureCamera(b);
        ConfigureTrash(b);
        ConfigureCrm(b);
        b.Entity<ReconciliationRun>(e => { e.ToTable("reconciliation_run", "ingest"); e.HasKey(x => x.RunId); });
        b.Entity<Measurement>(e =>
        {
            e.ToTable("measurement", "core");
            e.HasKey(x => x.MeasurementId);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<QuantityDefinition>().WithMany().HasForeignKey(x => x.QuantityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SourceMappingVersion>(e =>
        {
            e.ToTable("source_mapping_version", "core", t =>
                t.HasCheckConstraint("ck_source_mapping_interval", "effective_to IS NULL OR effective_to > effective_from"));
            e.HasKey(x => x.MappingVersionId);
            e.HasIndex(x => new { x.SignalSourceId, x.EffectiveFrom });
            e.HasOne<SignalSource>().WithMany().HasForeignKey(x => x.SignalSourceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PhysicalChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
            // Ràng buộc loại trừ chồng lấn (R-01/QA-06) được tạo bằng SQL trong migration (EF không mô hình hóa EXCLUDE).
        });

        b.Entity<IngestBatchJournal>(e =>
        {
            e.ToTable("batch_journal", "ingest");
            e.HasKey(x => x.BatchId);
            e.HasIndex(x => new { x.SourceIdentityId, x.AcceptedAt });
            e.Property(x => x.PayloadHash).HasMaxLength(64).IsFixedLength();
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.Receipt).HasColumnType("jsonb");
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestSample>(e =>
        {
            e.ToTable("sample_ledger", "ingest", t => t.HasCheckConstraint("ck_sample_status", "status IN ('ACCEPTED','QUARANTINED')"));
            e.HasKey(x => x.SampleId);
            e.HasIndex(x => new { x.SourceIdentityId, x.SourceSampleId, x.SignalSourceId, x.MeasurementId })
                .IsUnique().HasDatabaseName("ux_sample_identity");
            e.HasIndex(x => new { x.ProjectId, x.MeasuredAt });
            // 04/12/2026 (website chậm): mọi truy vấn «số đo mới nhất / đếm mẫu theo phép đo» trước quét toàn bảng 782 MB – chỉ mục gọn, đọc riêng chỉ mục
            e.HasIndex(x => new { x.MeasurementId, x.Status, x.MeasuredAt }).IncludeProperties(x => x.ServerReceivedAt).HasDatabaseName("ix_sample_ledger_measurement");
            e.Property(x => x.PayloadHash).HasMaxLength(64).IsFixedLength();
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestSampleConflict>(e =>
        {
            e.ToTable("sample_conflict", "ingest");
            e.HasKey(x => x.ConflictId);
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<IngestOutbox>(e =>
        {
            e.ToTable("outbox", "ingest");
            e.HasKey(x => x.JobId);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasOne<IngestBatchJournal>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureDevices(ModelBuilder b)
    {
        b.Entity<Unit>(e =>
        {
            e.ToTable("unit", "core");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).UseCollation("C"); // phân biệt hoa/thường: m ≠ M (SANFR §20)
            e.HasData(UnitSeed.All);
        });
        b.Entity<MonitoringPoint>(e =>
        {
            e.ToTable("monitoring_point", "core");
            e.HasKey(x => x.PointId);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Station>(e =>
        {
            e.ToTable("station", "core");
            e.HasKey(x => x.StationId);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Datalogger>(e =>
        {
            e.ToTable("datalogger", "core");
            e.HasKey(x => x.DataloggerId);
            e.HasIndex(x => new { x.Manufacturer, x.ModelCode, x.SerialNumber }).IsUnique();
            e.Property(x => x.ConnectionConfig).HasColumnType("jsonb");
            e.HasOne<DeviceProfile>().WithMany().HasForeignKey(x => x.ProfileCode).HasPrincipalKey(p => p.Code).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("ck_datalogger_transport",
                "transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT','WECON')"));
        });
        b.Entity<DeviceProfile>(e =>
        {
            e.ToTable("device_profile", "core", t =>
            {
                t.HasCheckConstraint("ck_device_profile_approval", "approval_status IN ('APPROVED','BLOCKED_VENDOR_SPEC','DRAFT')");
                t.HasCheckConstraint("ck_device_profile_clock", "clock_policy IN ('SOURCE_CLOCK','EDGE_ASSIGNED')");
            });
            e.HasKey(x => x.Code);
            e.HasData(DeviceProfileSeed.All);
        });
        b.Entity<RawArtifact>(e =>
        {
            e.ToTable("raw_artifact", "ingest", t =>
            {
                t.HasCheckConstraint("ck_raw_artifact_sha", "sha256 ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_raw_artifact_status", "parse_status IN ('PARSED','QUARANTINED','REJECTED','PENDING_PROFILE')");
            });
            e.HasKey(x => x.ArtifactId);
            e.HasIndex(x => new { x.SourceIdentityId, x.Sha256 }).IsUnique();
            e.HasIndex(x => new { x.ProjectId, x.ReceivedAt });
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CollectorHealth>(e =>
        {
            e.ToTable("collector_health", "ops");
            e.HasKey(x => x.SourceIdentityId);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<EdgeDiagnostic>(e =>
        {
            e.ToTable("edge_diagnostic", "ops");
            e.HasKey(x => x.DiagnosticId);
            e.HasIndex(x => new { x.SourceIdentityId, x.OccurredAt });
            e.Property(x => x.Detail).HasColumnType("jsonb");
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<UnregisteredDevice>(e =>
        {
            e.ToTable("unregistered_device", "ingest");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SourceIdentityId, x.Manufacturer, x.SerialNumber }).IsUnique();
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Collector>(e =>
        {
            e.ToTable("collector", "core");
            e.HasKey(x => x.CollectorId);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StationDeviceAssignment>(e =>
        {
            e.ToTable("station_device_assignment", "core", t =>
            {
                t.HasCheckConstraint("ck_sda_kind", "device_kind IN ('DATALOGGER','COLLECTOR')");
                t.HasCheckConstraint("ck_sda_interval", "effective_to IS NULL OR effective_to > effective_from");
            });
            e.HasKey(x => x.AssignmentId);
            e.HasIndex(x => new { x.DeviceId, x.EffectiveFrom });
            e.HasOne<Station>().WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PhysicalChannel>(e =>
        {
            e.ToTable("physical_channel", "core");
            e.HasKey(x => x.ChannelId);
            e.HasIndex(x => new { x.DataloggerId, x.ChannelCode }).IsUnique();
            e.HasOne<Datalogger>().WithMany().HasForeignKey(x => x.DataloggerId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PhysicalSensor>(e =>
        {
            e.ToTable("physical_sensor", "core");
            e.HasKey(x => x.SensorId);
            e.HasIndex(x => new { x.Manufacturer, x.ModelCode, x.SerialNumber }).IsUnique(); // ICD01-T04
            e.HasOne<SensorProfile>().WithMany().HasForeignKey(x => x.SensorProfileCode).OnDelete(DeleteBehavior.Restrict);
        });
        // ---------- G3 – lõi tính toán kỹ thuật (schema eng) ----------
        const string approvalCheck = "status IN ('DRAFT','APPROVED','REJECTED')";
        const string intervalCheck = "effective_to IS NULL OR effective_to > effective_from";
        b.Entity<SensorProfile>(e =>
        {
            e.ToTable("sensor_profile", "eng", t =>
            {
                t.HasCheckConstraint("ck_sensor_profile_status", "status IN ('DRAFT','VERIFIED','REJECTED')");
                t.HasCheckConstraint("ck_sensor_profile_level", "verification_level BETWEEN 1 AND 4");
            });
            e.HasKey(x => x.Code);
            e.HasData(SensorProfileSeed.All);
        });
        b.Entity<CalibrationVersion>(e =>
        {
            e.ToTable("calibration_version", "eng", t => { t.HasCheckConstraint("ck_calibration_status", approvalCheck); t.HasCheckConstraint("ck_calibration_interval", intervalCheck); });
            e.HasKey(x => x.CalibrationId);
            e.Property(x => x.Coefficients).HasColumnType("jsonb");
            e.Property(x => x.CoefficientUnits).HasColumnType("jsonb");
            e.HasIndex(x => new { x.SensorId, x.EffectiveFrom });
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ZeroReadingVersion>(e =>
        {
            e.ToTable("zero_reading", "eng", t =>
            {
                t.HasCheckConstraint("ck_zero_status", approvalCheck); t.HasCheckConstraint("ck_zero_interval", intervalCheck);
                t.HasCheckConstraint("ck_zero_kind", "zero_kind IN ('FACTORY','FIELD')");
                t.HasCheckConstraint("ck_zero_barometer", "(barometer_at_zero IS NULL) = (barometer_unit IS NULL)");
            });
            e.Property(x => x.ZeroKind).HasDefaultValue("FIELD");
            e.HasKey(x => x.ZeroId);
            e.HasIndex(x => new { x.SensorId, x.EffectiveFrom });
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
        });
        // ---------------- Cảnh báo vượt ngưỡng R01 (schema alm)
        b.Entity<ThresholdRule>(e =>
        {
            e.ToTable("threshold_rule", "alm", t =>
            {
                t.HasCheckConstraint("ck_rule_status", "status IN ('ACTIVE','REVOKED','SUPERSEDED','DRAFT','PENDING')"); // GD-4: nháp / chờ duyệt
                t.HasCheckConstraint("ck_rule_interval", "effective_to IS NULL OR effective_to > effective_from");
            });
            e.HasKey(x => x.RuleId);
            e.HasIndex(x => new { x.RuleKey, x.Revision }).IsUnique();
            e.HasIndex(x => new { x.ProjectId, x.MeasurementId });
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AlarmMeasurementState>(e => { e.ToTable("measurement_state", "alm"); e.HasKey(x => x.MeasurementId); });
        // Giai đoạn D: bản vẽ nền Đồ họa kiểu CAD – xóa mềm (Thùng rác), dự án xóa thì xóa theo
        b.Entity<DrawingSheet>(e =>
        {
            e.ToTable("drawing", "geo");
            e.HasKey(x => x.DrawingId);
            e.HasIndex(x => x.ProjectId);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.FileName).HasMaxLength(260);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.CrsId).HasMaxLength(64);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.SourceType).HasMaxLength(8);
            e.Property(x => x.ImageMime).HasMaxLength(32);
            e.Property(x => x.Georef).HasColumnType("jsonb");
            e.Property(x => x.Markup).HasColumnType("jsonb");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_drawing_kind", "kind IN ('PLAN','SECTION')");
                t.HasCheckConstraint("ck_drawing_source", "source_type IN ('CAD','IMAGE')");
                t.HasCheckConstraint("ck_drawing_group", "\"group\" IS NULL OR \"group\" IN ('TMB','MCD','MCN')"); // DH-1
            });
            e.Property(x => x.Group).HasMaxLength(4);
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.Block).HasMaxLength(60);
            e.Property(x => x.ViewDir).HasMaxLength(16);
            // GD-v3 7.4: thuộc tính chờ duyệt (người thứ hai duyệt)
            e.Property(x => x.PendingMeta).HasColumnType("jsonb");
            e.Property(x => x.MetaStatus).HasMaxLength(16);
            e.Property(x => x.MetaSubmittedBy).HasMaxLength(64);
            e.Property(x => x.MetaDecidedBy).HasMaxLength(64);
            e.Property(x => x.MetaRejectReason).HasMaxLength(1000);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });
        b.Entity<MonitoringLine>(e =>
        {
            e.ToTable("monitoring_line", "geo");
            e.HasKey(x => x.LineId);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique().HasFilter("deleted_at IS NULL");
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Geometry).HasColumnType("jsonb");
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.DeletedAt == null);
        });
        // Kiến trúc R01 tầng ①: kho tệp gốc (thông tin mô tả; byte trên đĩa theo SHA-256)
        b.Entity<SourceFile>(e =>
        {
            e.ToTable("source_file", "ingest");
            e.HasKey(x => new { x.ProjectId, x.Sha256, x.Kind });
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.FileName).HasMaxLength(260);
            e.Property(x => x.Mime).HasMaxLength(64);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_source_file_kind", "kind IN ('CSV','DRAWING','IMAGE')"));
        });
        b.Entity<DrawingPlacement>(e =>
        {
            e.ToTable("drawing_placement", "geo");
            e.HasKey(x => new { x.DrawingId, x.PointId });
            e.Property(x => x.UpdatedBy).HasMaxLength(64);
            e.HasOne<DrawingSheet>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Cascade);
        });
        // Kiến trúc R01 tầng ③: giá trị hiện thời – bảng phái sinh, xóa phép đo thì xóa theo (CASCADE)
        b.Entity<LatestValue>(e =>
        {
            e.ToTable("latest_value", "core");
            e.HasKey(x => x.MeasurementId);
            e.HasIndex(x => x.ProjectId);
            e.Property(x => x.Source).HasMaxLength(8);
            e.Property(x => x.Unit).HasMaxLength(32);
            e.Property(x => x.Quality).HasMaxLength(32);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_latest_value_source", "source IN ('RAW','ENG')"));
        });
        b.Entity<AlarmEvaluation>(e =>
        {
            e.ToTable("evaluation", "alm");
            e.HasKey(x => x.EvaluationId);
            e.HasIndex(x => new { x.RuleId, x.ReadingKey, x.ResultVersion }).IsUnique(); // gửi lặp không đánh giá hai lần (ALM-SRS-23)
            e.HasIndex(x => new { x.MeasurementId, x.MeasuredAt });
        });
        b.Entity<AlarmEpisode>(e =>
        {
            e.ToTable("episode", "alm", t => t.HasCheckConstraint("ck_episode_status", "status IN ('ACTIVE','CLEARED')"));
            e.HasKey(x => x.EpisodeId);
            e.HasIndex(x => x.MeasurementId).IsUnique().HasFilter("status = 'ACTIVE'").HasDatabaseName("ux_episode_one_active"); // đa tiến trình không tạo hai episode (ALM-TC-040)
            e.HasIndex(x => new { x.ProjectId, x.Status, x.LastMeasuredAt });
        });
        b.Entity<AlarmTransition>(e =>
        {
            e.ToTable("transition", "alm");
            e.HasKey(x => x.TransitionId);
            e.HasIndex(x => new { x.EpisodeId, x.Seq }).IsUnique();
        });
        b.Entity<AlarmReadReceipt>(e => { e.ToTable("read_receipt", "alm"); e.HasKey(x => new { x.EpisodeId, x.AccountId }); });
        b.Entity<SetupChange>(e => // GD-4 (5.2) thiết lập chờ duyệt
        {
            e.ToTable("setup_change", "core");
            e.HasKey(x => x.ChangeId);
            e.Property(x => x.PlanJson).HasColumnType("jsonb");
            e.Property(x => x.Summary).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.RejectReason).HasMaxLength(1000);
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            // mỗi dự án tối đa MỘT bản chờ duyệt – tránh hai bản thiết lập ghi đè nhau
            e.HasIndex(x => x.ProjectId).IsUnique().HasFilter("status = 'PENDING'").HasDatabaseName("ux_setup_change_pending");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ReportDraft>(e => // GD-4 (3.3) phê duyệt bản nháp báo cáo
        {
            e.ToTable("report_draft", "core");
            e.HasKey(x => x.DraftId);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.PeriodLabel).HasMaxLength(200);
            e.Property(x => x.Format).HasMaxLength(8);
            e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.RejectReason).HasMaxLength(1000);
            e.Property(x => x.RequestJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ReadingReview>(e => // GD-5 (3.2) «Xem xét từng số»
        {
            e.ToTable("reading_review", "ingest");
            e.HasKey(x => x.ReviewId);
            e.Property(x => x.Decision).HasMaxLength(16);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.HasIndex(x => new { x.MeasurementId, x.MeasuredAt }).IsUnique();
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AlarmFieldCheck>(e =>
        {
            e.ToTable("field_check", "alm");
            e.HasKey(x => x.CheckId);
            e.Property(x => x.Note).HasMaxLength(2000);
            e.HasIndex(x => x.EpisodeId);
            e.HasOne<AlarmEpisode>().WithMany().HasForeignKey(x => x.EpisodeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AlarmNotification>(e =>
        {
            e.ToTable("notification", "alm");
            e.HasKey(x => x.NotificationId);
            // không gửi trùng (ALM-SRS-45); RS-26: mỗi (bậc, lần nhắc, địa chỉ) của một lần lên cấp một dòng
            e.HasIndex(x => new { x.TransitionId, x.Channel, x.Tier, x.Reminder, x.Target }).IsUnique();
            e.Property(x => x.Target).HasMaxLength(200).HasDefaultValue("");
            e.Property(x => x.Error).HasMaxLength(500);
        });

        // ---------------- Analytics & QA R01 (schema ana)
        b.Entity<AnalysisRun>(e =>
        {
            e.ToTable("analysis_run", "ana");
            e.HasKey(x => x.RunId);
            e.HasIndex(x => new { x.ProjectId, x.InputFingerprint }).IsUnique(); // cùng đầu vào/tham số → cùng phiên (ANA-SRS-061)
            e.HasIndex(x => new { x.MeasurementId, x.CreatedAt });
        });
        b.Entity<AnomalyCase>(e =>
        {
            e.ToTable("anomaly_case", "ana");
            e.HasKey(x => x.CaseId);
            e.HasIndex(x => x.RunId);
            e.HasIndex(x => new { x.ProjectId, x.OnsetAt });
        });
        b.Entity<AnomalyReview>(e =>
        {
            e.ToTable("anomaly_review", "ana", t => t.HasCheckConstraint("ck_review_class",
                "classification IN ('CAN_XAC_MINH','LOI_THIET_BI','DAO_DONG_BINH_THUONG','UNG_XU_THAT_GIAI_THICH_DUOC','UNG_XU_THAT_CHUA_GIAI_THICH_DUOC')"));
            e.HasKey(x => x.ReviewId);
            e.HasIndex(x => new { x.CaseId, x.ReviewedAt });
        });
        b.Entity<AnalysisConclusion>(e => // GD-v3 3.3: kỹ sư chọn 1/4 loại kết luận của phiên phân tích
        {
            e.ToTable("analysis_conclusion", "ana", t => t.HasCheckConstraint("ck_conclusion_class",
                "classification IN ('LOI_THIET_BI','DAO_DONG_BINH_THUONG','CAN_XAC_MINH','UNG_XU_THAT')"));
            e.HasKey(x => x.ConclusionId);
            e.Property(x => x.Classification).HasMaxLength(32);
            e.Property(x => x.SuggestedText).HasMaxLength(4000);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.ChosenBy).HasMaxLength(64);
            e.HasIndex(x => new { x.RunId, x.ChosenAt });
            e.HasIndex(x => new { x.ProjectId, x.ChosenAt });
        });

        // ---------------- Menu 13 Bảo trì R01 (schema mnt)
        b.Entity<MaintenancePlan>(e =>
        {
            e.ToTable("plan", "mnt", t => t.HasCheckConstraint("ck_plan_interval", "interval_days BETWEEN 1 AND 3660"));
            e.HasKey(x => x.PlanId);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.ProjectId);
        });
        b.Entity<WorkOrder>(e =>
        {
            e.ToTable("work_order", "mnt", t => t.HasCheckConstraint("ck_wo_status", "status IN ('CAN_THUC_HIEN','DANG_THUC_HIEN','HOAN_THANH','DA_HUY')"));
            e.HasKey(x => x.WorkOrderId);
            e.Property(x => x.Version).IsConcurrencyToken(); // hai người sửa cùng phiếu → xung đột rõ (REQ-MNT-033)
            e.HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique(); // lặp thao tác/sự kiện không tạo phiếu trùng (REQ-MNT-032)
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.ProjectId, x.Status, x.DueAt });
            e.HasIndex(x => x.TargetId);
        });
        b.Entity<MaintenanceEvidence>(e =>
        {
            e.ToTable("evidence", "mnt");
            e.HasKey(x => x.EvidenceId);
            e.HasIndex(x => x.WorkOrderId);
        });

        b.Entity<BaselineVersion>(e =>
        {
            e.ToTable("baseline_version", "eng", t =>
            {
                t.HasCheckConstraint("ck_baseline_status", approvalCheck); t.HasCheckConstraint("ck_baseline_interval", intervalCheck);
                t.HasCheckConstraint("ck_baseline_period", "period_to > period_from");
            });
            e.HasKey(x => x.BaselineId);
            e.HasIndex(x => new { x.MeasurementId, x.EffectiveFrom });
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<FormulaVersion>(e =>
        {
            e.ToTable("formula_version", "eng", t => { t.HasCheckConstraint("ck_formula_status", approvalCheck); t.HasCheckConstraint("ck_formula_interval", intervalCheck); });
            e.HasKey(x => x.FormulaId);
            e.Property(x => x.Parameters).HasColumnType("jsonb");
            e.HasIndex(x => new { x.OutputMeasurementId, x.EffectiveFrom });
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.OutputMeasurementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.FrequencyMeasurementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.TemperatureMeasurementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CalculationRun>(e =>
        {
            e.ToTable("calculation_run", "eng", t =>
            {
                t.HasCheckConstraint("ck_run_kind", "kind IN ('AUTO','RECALC')");
                t.HasCheckConstraint("ck_run_status", "status IN ('RUNNING','DONE','FAILED')");
            });
            e.HasKey(x => x.RunId);
            e.HasIndex(x => new { x.ProjectId, x.StartedAt });
            e.HasOne<FormulaVersion>().WithMany().HasForeignKey(x => x.FormulaId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<FormulaWatermark>(e =>
        {
            e.ToTable("formula_watermark", "eng");
            e.HasKey(x => x.FormulaId);
            e.HasOne<FormulaVersion>().WithMany().HasForeignKey(x => x.FormulaId).OnDelete(DeleteBehavior.Restrict);
        });
        // QM-13: hàng đợi tính lại nền. Dữ liệu phụ (không phải số gốc) → xóa công thức/dự án vĩnh viễn thì xóa theo (CASCADE), không chặn Thùng rác.
        b.Entity<RecalcJob>(e =>
        {
            e.ToTable("recalc_job", "eng", t =>
            {
                t.HasCheckConstraint("ck_recalc_job_status", "status IN ('QUEUED','RUNNING','DONE','FAILED')");
                t.HasCheckConstraint("ck_recalc_job_range", "to_time > from_time");
                t.HasCheckConstraint("ck_recalc_job_chunks", "chunk_done >= 0 AND chunk_done <= chunk_count");
            });
            e.HasKey(x => x.JobId);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.RequestedBy).HasMaxLength(100);
            e.Property(x => x.WorkerId).HasMaxLength(200);
            e.Property(x => x.Error).HasMaxLength(1000);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt }); // worker lấy việc
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });  // màn hình / GET trạng thái
            e.HasIndex(x => x.FormulaId);
            e.HasOne<FormulaVersion>().WithMany().HasForeignKey(x => x.FormulaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        // ---------- GIS-W1 (schema geo) ----------
        b.Entity<LocalCrs>(e =>
        {
            e.ToTable("local_crs", "geo", t => t.HasCheckConstraint("ck_local_crs_status", approvalCheck));
            e.HasKey(x => x.Code);
        });
        b.Entity<GeometryVersion>(e =>
        {
            e.ToTable("geometry_version", "geo", t =>
            {
                t.HasCheckConstraint("ck_geometry_status", approvalCheck);
                t.HasCheckConstraint("ck_geometry_interval", intervalCheck);
                t.HasCheckConstraint("ck_geometry_object_kind", "object_kind IN ('PROJECT','STATION','POINT')");
                t.HasCheckConstraint("ck_geometry_kind", "kind IN ('DESIGN','AS_BUILT')");
                t.HasCheckConstraint("ck_geometry_elevation_type", "elevation_type IS NULL OR elevation_type IN ('ENGINEERING','ELLIPSOIDAL')");
                t.HasCheckConstraint("ck_geometry_wgs84", "(wgs84_lon IS NULL) = (wgs84_lat IS NULL) AND (wgs84_lon IS NULL OR (wgs84_lon BETWEEN -180 AND 180 AND wgs84_lat BETWEEN -90 AND 90))");
            });
            e.HasKey(x => x.GeometryId);
            e.Property(x => x.Wgs84Lon).HasColumnName("wgs84_lon");
            e.Property(x => x.Wgs84Lat).HasColumnName("wgs84_lat");
            e.HasIndex(x => new { x.ProjectId, x.ObjectKind, x.ObjectId });
            e.HasIndex(x => new { x.ProjectId, x.Wgs84Lon, x.Wgs84Lat });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DepthPosition>(e =>
        {
            e.ToTable("depth_position", "geo", t =>
            {
                t.HasCheckConstraint("ck_depth_status", approvalCheck);
                t.HasCheckConstraint("ck_depth_interval", intervalCheck);
                t.HasCheckConstraint("ck_depth_md", "measured_depth_m >= 0");
            });
            e.HasKey(x => x.DepthId);
            e.HasIndex(x => new { x.PointId, x.MeasuredDepthM });
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<GeoImportBatch>(e =>
        {
            e.ToTable("import_batch", "geo", t =>
            {
                t.HasCheckConstraint("ck_import_status", "status IN ('PREVIEW','CONFIRMED','DISCARDED')");
                t.HasCheckConstraint("ck_import_format", "format IN ('CSV','GEOJSON')");
            });
            e.HasKey(x => x.BatchId);
            e.Property(x => x.Preview).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<MeasurementElement>(e =>
        {
            e.ToTable("measurement_element", "core");
            e.HasKey(x => x.ElementId);
            e.HasIndex(x => new { x.SensorId, x.ElementCode }).IsUnique();
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<InstallationVersion>(e =>
        {
            e.ToTable("installation_version", "core", t =>
                t.HasCheckConstraint("ck_installation_interval", "effective_to IS NULL OR effective_to > effective_from"));
            e.HasKey(x => x.InstallationVersionId);
            e.HasIndex(x => new { x.PointId, x.EffectiveFrom });
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PhysicalSensor>().WithMany().HasForeignKey(x => x.SensorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MeasurementElement>().WithMany().HasForeignKey(x => x.ElementId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Thùng rác (QĐ 24/11/2026): đối tượng đã xóa ẩn khỏi MỌI truy vấn bằng bộ lọc toàn cục; màn Thùng rác/khôi phục dùng IgnoreQueryFilters.
    /// Chỉ mục duy nhất chỉ xét bản chưa xóa → đặt lại mã/tên/serial cũ sau khi xóa nhầm được.
    /// </summary>
    private static void ConfigureTrash(ModelBuilder b)
    {
        const string live = "deleted_at IS NULL";
        b.Entity<Customer>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => x.Code).IsUnique().HasFilter(live); });
        b.Entity<Project>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.CustomerId, x.Code }).IsUnique().HasFilter(live); });
        b.Entity<Account>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => x.Email).IsUnique().HasFilter(live); });
        b.Entity<Datalogger>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.Manufacturer, x.ModelCode, x.SerialNumber }).IsUnique().HasFilter(live); });
        b.Entity<MonitoringPoint>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique().HasFilter(live); });
        b.Entity<PhysicalSensor>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.Manufacturer, x.ModelCode, x.SerialNumber }).IsUnique().HasFilter(live); });
        b.Entity<Measurement>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique().HasFilter(live); });
        b.Entity<AnalysisRun>(e => { e.HasQueryFilter(x => x.DeletedAt == null); e.HasIndex(x => new { x.ProjectId, x.InputFingerprint }).IsUnique().HasFilter(live); });
        b.Entity<MaintenancePlan>(e => e.HasQueryFilter(x => x.DeletedAt == null));
        b.Entity<WorkOrder>(e => e.HasQueryFilter(x => x.DeletedAt == null));
        // Truyền dữ liệu về cơ quan quản lý (TT 17/2021 Phụ lục III; TT 64/2025)
        b.Entity<TransferDestination>(e =>
        {
            e.ToTable("destination", "xfer", t =>
            {
                t.HasCheckConstraint("ck_destination_protocol", "protocol IN ('FTP','FTPS','SFTP','HTTPS','EMAIL')");
                t.HasCheckConstraint("ck_destination_format", "format IN ('TT17_FTP_01','TT17_FTP_02','TT17_FTP_03','TT17_JSON','CSV')");
                t.HasCheckConstraint("ck_destination_interval", "interval_minutes BETWEEN 1 AND 1440");
            });
            e.HasKey(x => x.DestinationId);
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TransferItem>(e =>
        {
            e.ToTable("item", "xfer");
            e.HasKey(x => x.ItemId);
            e.HasIndex(x => new { x.DestinationId, x.MeasurementId }).IsUnique();
            e.HasOne<TransferDestination>().WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TransferLog>(e =>
        {
            e.ToTable("log", "xfer");
            e.HasKey(x => x.LogId);
            e.HasIndex(x => new { x.DestinationId, x.StartedAt });
            e.HasOne<TransferDestination>().WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<EdgeMachine>(e =>
        {
            e.ToTable("edge_machine", "ops");
            e.HasKey(x => x.MachineId);
            e.HasIndex(x => x.SecretHash).IsUnique();
            e.HasIndex(x => x.SourceIdentityId);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.SetNull); // xóa vĩnh viễn dự án → máy về "chưa gán"
        });
        b.Entity<EdgeMachineIdentity>(e =>
        {
            e.ToTable("edge_machine_identity", "ops");
            e.HasKey(x => new { x.MachineId, x.SourceIdentityId });
            e.HasIndex(x => x.SourceIdentityId).IsUnique();
            e.HasOne<EdgeMachine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Gateway>(e =>
        {
            e.ToTable("gateway", "core", t => t.HasCheckConstraint("ck_gateway_status", "status IN ('active','disabled')"));
            e.HasKey(x => x.GatewayId);
            e.Property(x => x.Config).HasColumnType("jsonb");
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique().HasFilter(live);
            e.HasIndex(x => x.SourceIdentityId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        // Tools công khai (27/11/2026): khách để lại email + đếm lượt dùng ẩn danh – không lưu số liệu tính toán
        b.Entity<ToolLead>(e =>
        {
            e.ToTable("tool_lead", "ops");
            e.HasKey(x => x.LeadId);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.KeyHash).IsUnique();
        });
        b.Entity<ToolUsage>(e =>
        {
            e.ToTable("tool_usage", "ops");
            e.HasKey(x => new { x.Day, x.Tool, x.Tier });
        });
        b.Entity<CalibrationCheckRecord>(e =>
        {
            e.ToTable("calibration_check", "eng", t => t.HasCheckConstraint("ck_calibration_check_verdict", "verdict IN ('PASS','WARN','FAIL','SKIPPED')"));
            e.HasKey(x => x.CheckId);
            e.Property(x => x.Coefficients).HasColumnType("jsonb");
            e.Property(x => x.Rows).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.PointId, x.SignalCode, x.At });
        });
        b.Entity<AssistantQuestion>(e =>
        {
            e.ToTable("assistant_question", "ops");
            e.HasKey(x => x.QuestionId);
            e.HasIndex(x => x.At);
        });
        b.Entity<AssistantUsage>(e =>
        {
            e.ToTable("assistant_usage", "ops");
            e.HasKey(x => new { x.Month, x.CustomerKey });
        });
        // AitoGeoConvert R02 (29/11/2026): tệp tải lên + tác vụ chuyển đổi – schema gc
        b.Entity<GcFile>(e =>
        {
            e.ToTable("file", "gc", t => t.HasCheckConstraint("ck_gc_file_status", "upload_status IN ('UPLOADING','UPLOADED','REJECTED','EXPIRED')"));
            e.HasKey(x => x.FileId);
            e.Property(x => x.Metadata).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasIndex(x => x.ExpiresAt);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<GcJob>(e =>
        {
            e.ToTable("job", "gc", t => t.HasCheckConstraint("ck_gc_job_status",
                "status IN ('UPLOADING','UPLOADED','INSPECTING','NEEDS_CONFIRMATION','READY','QUEUED','RUNNING','VERIFYING','COMPLETED','COMPLETED_WITH_WARNINGS','FAILED','CANCELLED')"));
            e.HasKey(x => x.JobId);
            foreach (var p in new[] { nameof(GcJob.Spec), nameof(GcJob.Counts), nameof(GcJob.Warnings), nameof(GcJob.Errors), nameof(GcJob.ResultAssets), nameof(GcJob.Verification), nameof(GcJob.Confirmations) })
                e.Property(p).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.OwnerId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<GatewaySequenceState>(e =>
        {
            e.ToTable("gateway_sequence", "ops");
            e.HasKey(x => new { x.GatewayId, x.BootId });
        });
        b.Entity<TrashItem>(e =>
        {
            e.ToTable("trash_item", "ops", t => t.HasCheckConstraint("ck_trash_kind",
                "kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','GATEWAY','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN','DRAWING')")); // DH-3: bản vẽ
            e.HasKey(x => x.TrashId);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.DeletedAt });
            e.HasIndex(x => new { x.Kind, x.ObjectId });
        });
    }

    /// <summary>Schema ds – AitoDam Safety (DS_001). Trigger bất biến + quyền: trong migration.</summary>
    private static void ConfigureCamera(ModelBuilder b)
    {
        static string In(IEnumerable<string> v) => string.Join(",", v.Select(k => "'" + k + "'"));
        b.Entity<Camera>(e =>
        {
            e.ToTable("camera", "cam", t =>
            {
                t.HasCheckConstraint("ck_cam_status", $"status IN ({In(AitoGSM.Domain.Camera.CamStatus.All)})");
                t.HasCheckConstraint("ck_cam_kind", "device_kind IN ('IP','NVR_CHANNEL','CLOUD')");
                t.HasCheckConstraint("ck_cam_brand", $"brand IN ({In(AitoGSM.Domain.Camera.Brands.All)})");
            });
            e.HasKey(x => x.CameraId);
            e.Property(x => x.Capabilities).HasColumnType("jsonb");
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => new { x.ProjectId, x.SerialHash }).IsUnique().HasFilter("serial_hash IS NOT NULL").HasDatabaseName("ux_cam_serial");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.LocationPointId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<CameraConnection>(e =>
        {
            e.ToTable("connection", "cam", t =>
            {
                t.HasCheckConstraint("ck_cam_transport", "transport_kind IN ('FIXED_INTERNET','FIBER','CELLULAR','LAN','CLOUD')");
                t.HasCheckConstraint("ck_cam_source", "source_kind IN ('DIRECT','NVR','CLOUD')");
                t.HasCheckConstraint("ck_cam_protocol", "protocol IN ('ONVIF','RTSP','CLOUD')");
            });
            e.HasKey(x => x.ConnectionId);
            e.HasIndex(x => x.CameraId).IsUnique();
            e.HasIndex(x => new { x.MachineId, x.Host, x.ChannelNumber });
            e.HasOne<Camera>().WithMany().HasForeignKey(x => x.CameraId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<EdgeMachine>().WithMany().HasForeignKey(x => x.MachineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CameraSensorLink>(e =>
        {
            e.ToTable("sensor_link", "cam", t => t.HasCheckConstraint("ck_cam_rel", "relation_kind IN ('VIEW_OF','NEARBY')"));
            e.HasKey(x => new { x.CameraId, x.PointId });
            e.HasIndex(x => x.PointId);
            e.HasOne<Camera>().WithMany().HasForeignKey(x => x.CameraId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CameraDiscoverySession>(e =>
        {
            e.ToTable("discovery_session", "cam", t => t.HasCheckConstraint("ck_cam_disc_status", "status IN ('DISCOVERING','DONE','FAILED')"));
            e.HasKey(x => x.SessionId);
            e.Property(x => x.Networks).HasColumnType("jsonb"); e.Property(x => x.Candidates).HasColumnType("jsonb");
            e.HasIndex(x => x.ExpiresAt);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CameraConnectionTest>(e =>
        {
            e.ToTable("connection_test", "cam");
            e.HasKey(x => x.TestId);
            e.Property(x => x.Result).HasColumnType("jsonb");
            e.HasIndex(x => x.ExpiresAt);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CameraEventLink>(e =>
        {
            e.ToTable("event_link", "cam", t => t.HasCheckConstraint("ck_cam_evt_status", "status IN ('OK','FAILED')"));
            e.HasKey(x => x.LinkId);
            e.HasIndex(x => new { x.CameraId, x.EpisodeId }).IsUnique();
            e.HasIndex(x => x.EpisodeId);
            e.HasOne<Camera>().WithMany().HasForeignKey(x => x.CameraId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AlarmEpisode>().WithMany().HasForeignKey(x => x.EpisodeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CameraAudit>(e =>
        {
            e.ToTable("audit", "cam");
            e.HasKey(x => x.AuditId);
            e.Property(x => x.Detail).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProjectId, x.At });
        });
        b.Entity<CameraCloudAccount>(e =>
        {
            e.ToTable("cloud_account", "cam", t => t.HasCheckConstraint("ck_cam_cloud_provider", "provider IN ('IMOU')"));
            e.HasKey(x => x.AccountId);
            e.HasIndex(x => new { x.ProjectId, x.Provider }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureDamSafe(ModelBuilder b)
    {
        static string In(IEnumerable<string> v) => string.Join(",", v.Select(k => "'" + k + "'"));
        b.Entity<DamConfig>(e =>
        {
            e.ToTable("dam_config", "ds");
            e.HasKey(x => x.ConfigId);
            e.Property(x => x.Config).HasColumnType("jsonb");
            e.HasIndex(x => x.DamId).IsUnique().HasFilter("superseded_at IS NULL").HasDatabaseName("ux_dam_config_current");
            e.HasIndex(x => new { x.DamId, x.Revision }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DsAnalysisRun>(e =>
        {
            e.ToTable("analysis_run", "ds", t => t.HasCheckConstraint("ck_ds_run_module", $"module IN ({In(DsModules.All)})"));
            e.HasKey(x => x.RunId);
            e.Property(x => x.Result).HasColumnType("jsonb");
            e.HasIndex(x => new { x.DamId, x.Module, x.Subject, x.CalculatedAt });
            e.HasIndex(x => new { x.DamId, x.Module, x.Subject, x.InputFingerprint, x.ConfigRevision, x.AlgorithmVersion }).IsUnique(); // chống trùng kết quả
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SafetyEvent>(e =>
        {
            e.ToTable("safety_event", "ds", t =>
            {
                t.HasCheckConstraint("ck_ds_event_status", $"status IN ({In(AitoGSM.Domain.DamSafe.EventStatus.All)})");
                t.HasCheckConstraint("ck_ds_event_source", "source IN ('ALARM','ANALYSIS','FIELD','DATA_LOSS')");
            });
            e.HasKey(x => x.EventId);
            e.Property(x => x.Evidence).HasColumnType("jsonb");
            e.HasIndex(x => x.DedupKey).IsUnique().HasFilter("status NOT IN ('CLOSED','DUPLICATE_LINKED')").HasDatabaseName("ux_ds_event_open_dedup");
            e.HasIndex(x => new { x.ProjectId, x.Status, x.LevelRank });
            e.HasIndex(x => x.AlarmEpisodeId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SafetyEventAction>(e =>
        {
            e.ToTable("event_action", "ds");
            e.HasKey(x => x.ActionId);
            e.Property(x => x.Data).HasColumnType("jsonb");
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => new { x.EventId, x.At });
            e.HasOne<SafetyEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<NotifyChannel>(e =>
        {
            e.ToTable("notify_channel", "ds", t => t.HasCheckConstraint("ck_ds_channel_kind", "kind IN ('EMAIL','TELEGRAM')"));
            e.HasKey(x => x.ChannelId);
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<NotifyDelivery>(e =>
        {
            e.ToTable("notify_delivery", "ds");
            e.HasKey(x => x.DeliveryId);
            e.HasIndex(x => new { x.EventId, x.At });
        });
        b.Entity<DsReport>(e =>
        {
            e.ToTable("report", "ds", t => t.HasCheckConstraint("ck_ds_report_scope", "scope IN ('SHIFT','DAY','MONTH','EVENT')"));
            e.HasKey(x => x.ReportId);
            e.Property(x => x.SourceRevisions).HasColumnType("jsonb");
            e.HasIndex(x => new { x.DamId, x.Scope, x.PeriodStart, x.Layer, x.Version }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<FieldLog>(e =>
        {
            e.ToTable("field_log", "ds", t => t.HasCheckConstraint("ck_ds_field_kind", "kind IN ('SHIFT','FIELD_CHECK')"));
            e.HasKey(x => x.EntryId);
            e.Property(x => x.Checklist).HasColumnType("jsonb");
            e.HasIndex(x => new { x.DamId, x.At });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DsAttachment>(e =>
        {
            e.ToTable("attachment", "ds");
            e.HasKey(x => x.AttachmentId);
            e.HasIndex(x => x.EventId); e.HasIndex(x => x.EntryId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>Schema fc – nền phân tích, dự báo (FC_001). Ràng buộc không chồng lấn, trigger bất biến, quyền: trong migration.</summary>
    private static void ConfigureForecast(ModelBuilder b)
    {
        const string live = "deleted_at IS NULL";
        static string In(IEnumerable<string> v) => string.Join(",", v.Select(k => "'" + k + "'"));
        b.Entity<StructureProfile>(e =>
        {
            e.ToTable("structure_profile", "fc", t => t.HasCheckConstraint("ck_structure_kind", $"kind IN ({In(StructureKinds.All)})"));
            e.HasKey(x => x.VersionId);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => x.StructureId).IsUnique().HasFilter("superseded_at IS NULL AND " + live);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SeriesRole>(e =>
        {
            e.ToTable("series_role", "fc", t =>
            {
                t.HasCheckConstraint("ck_series_role", $"role IN ({In(SeriesRoles.Dimension.Keys)})");
                t.HasCheckConstraint("ck_series_role_sign", "sign IN (-1, 1)");
                t.HasCheckConstraint("ck_series_role_interval", "effective_to IS NULL OR effective_to > effective_from");
            });
            e.HasKey(x => x.RoleId);
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.Role });
            e.HasIndex(x => x.MeasurementId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BaselineVersion>().WithMany().HasForeignKey(x => x.BaselineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<LoadEvent>(e =>
        {
            e.ToTable("load_event", "fc", t =>
            {
                t.HasCheckConstraint("ck_load_event_kind", $"kind IN ({In(LoadEventKinds.All)})");
                t.HasCheckConstraint("ck_load_event_interval", "end_at IS NULL OR end_at > start_at");
            });
            e.HasKey(x => x.EventId);
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.StartAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ManualSource>(e =>
        {
            e.ToTable("manual_source", "fc");
            e.HasKey(x => x.ProjectId);
            e.HasIndex(x => x.SourceIdentityId).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SourceIdentity>().WithMany().HasForeignKey(x => x.SourceIdentityId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ManualCorrection>(e =>
        {
            e.ToTable("manual_correction", "fc");
            e.HasKey(x => x.CorrectionId);
            e.HasIndex(x => new { x.MeasurementId, x.MeasuredAt });
            e.HasIndex(x => x.OldSourceSampleId).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SurveyEpoch>(e =>
        {
            e.ToTable("survey_epoch", "fc", t =>
            {
                t.HasCheckConstraint("ck_epoch_method", "method IN ('LEVELING','TOTAL_STATION','GNSS','PLUMB','MANUAL')");
                t.HasCheckConstraint("ck_epoch_source", "adjustment_source IN ('AITO_LEVELNET','AITO_PLANNET','EXTERNAL','NONE')");
            });
            e.HasKey(x => x.EpochId);
            e.Property(x => x.Stats).HasColumnType("jsonb");
            e.Property(x => x.Points).HasColumnType("jsonb");
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.EpochAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ModelVersion>(e =>
        {
            e.ToTable("model_version", "fc", t =>
            {
                t.HasCheckConstraint("ck_model_approval", "approval_status IN ('DRAFT','APPROVED','REJECTED')");
                t.HasCheckConstraint("ck_model_window", "window_to > window_from");
            });
            e.HasKey(x => x.ModelId);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.Property(x => x.Result).HasColumnType("jsonb");
            e.Property(x => x.Acceptance).HasColumnType("jsonb");
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.MeasurementId, x.CreatedAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Measurement>().WithMany().HasForeignKey(x => x.MeasurementId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ForecastScenario>(e =>
        {
            e.ToTable("scenario", "fc");
            e.HasKey(x => x.ScenarioId);
            e.Property(x => x.Inputs).HasColumnType("jsonb");
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ForecastRun>(e =>
        {
            e.ToTable("forecast_run", "fc");
            e.HasKey(x => x.RunId);
            e.Property(x => x.Series).HasColumnType("jsonb");
            e.Property(x => x.Outputs).HasColumnType("jsonb");
            e.Property(x => x.Warnings).HasColumnType("jsonb");
            e.HasQueryFilter(x => x.DeletedAt == null);
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasIndex(x => x.ModelId);
            e.HasOne<ModelVersion>().WithMany().HasForeignKey(x => x.ModelId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ForecastScenario>().WithMany().HasForeignKey(x => x.ScenarioId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PointAttr>(e =>
        {
            e.ToTable("point_attr", "fc");
            e.HasKey(x => x.AttrId);
            e.HasIndex(x => x.PointId).IsUnique().HasFilter("superseded_at IS NULL");
            e.HasIndex(x => new { x.ProjectId, x.SectionCode });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MonitoringPoint>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ForecastJob>(e =>
        {
            e.ToTable("job", "fc", t => t.HasCheckConstraint("ck_job_status", "status IN ('QUEUED','RUNNING','DONE','FAILED','CANCELLED')"));
            e.HasKey(x => x.JobId);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.ProjectId);
        });
    }

    /// <summary>WEB-05 (AITOGY-GSM-WEB-R01): khách liên hệ từ trang công khai – schema crm (GRANT cho aito_app trong migration WEB_001).</summary>
    private static void ConfigureCrm(ModelBuilder b)
    {
        b.Entity<Lead>(e =>
        {
            e.ToTable("lead", "crm", t =>
            {
                t.HasCheckConstraint("ck_crm_lead_need", "need IN ('trinh-dien','bao-gia','thiet-bi','khac')");
                t.HasCheckConstraint("ck_crm_lead_file_type", "file_type IS NULL OR file_type IN ('xlsx','pdf','png','jpg')");
                t.HasCheckConstraint("ck_crm_lead_consent", "consent");
            });
            e.HasKey(x => x.LeadId);
            e.Property(x => x.FullName).HasMaxLength(120);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Organization).HasMaxLength(200);
            e.Property(x => x.Need).HasMaxLength(20);
            e.Property(x => x.Project).HasMaxLength(20);
            e.Property(x => x.PreferredTime).HasMaxLength(100);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.FileOriginalName).HasMaxLength(255);
            e.Property(x => x.FileStoredName).HasMaxLength(80);
            e.Property(x => x.FileType).HasMaxLength(8);
            foreach (var u in new[] { nameof(Lead.UtmSource), nameof(Lead.UtmMedium), nameof(Lead.UtmCampaign), nameof(Lead.UtmContent) }) e.Property(u).HasMaxLength(200);
            e.Property(x => x.SourcePage).HasMaxLength(300);
            e.Property(x => x.EmailStatus).HasMaxLength(20);
            e.Property(x => x.TelegramStatus).HasMaxLength(20);
            e.Property(x => x.NotifyError).HasMaxLength(1000);
            e.HasIndex(x => x.ReceivedAt);
        });

        b.Entity<ThuDen>(e =>
        {
            e.ToTable("thu_den", "crm");
            e.HasKey(x => x.ThuDenId);
            e.Property(x => x.GmailMessageId).HasMaxLength(64);
            e.Property(x => x.GmailThreadId).HasMaxLength(64);
            e.Property(x => x.FromAddress).HasMaxLength(320);
            e.Property(x => x.FromName).HasMaxLength(200);
            e.Property(x => x.Subject).HasMaxLength(300);
            e.Property(x => x.BodyText).HasMaxLength(4000);
            e.HasIndex(x => x.GmailMessageId).IsUnique();
            e.HasIndex(x => x.ReceivedAt);
        });
    }

    private static void ConfigureAccess(ModelBuilder b)
    {
        b.Entity<Account>(e =>
        {
            e.ToTable("account", "auth", t =>
            {
                t.HasCheckConstraint("ck_account_role", "role IN ('AITOGY_ADMIN','CUSTOMER_VIEWER')");
                t.HasCheckConstraint("ck_account_customer_role", "(role = 'CUSTOMER_VIEWER') = (customer_id IS NOT NULL)");
                t.HasCheckConstraint("ck_account_email_lower", "email = lower(email)");
            });
            e.HasKey(x => x.AccountId);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProjectGrant>(e =>
        {
            e.ToTable("project_grant", "auth", t =>
                t.HasCheckConstraint("ck_grant_interval", "effective_to IS NULL OR effective_to > effective_from"));
            e.HasKey(x => x.GrantId);
            e.HasIndex(x => new { x.AccountId, x.ProjectId });
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AuditEvent>(e =>
        {
            e.ToTable("audit_event", "ops");
            e.HasKey(x => x.AuditId);
            e.HasIndex(x => new { x.ProjectId, x.At });
            e.Property(x => x.Detail).HasColumnType("jsonb");
        });
    }
}