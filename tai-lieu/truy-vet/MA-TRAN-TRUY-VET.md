# Ma trận truy vết yêu cầu – mã – test (tự sinh, AR5 R04)

Sinh bằng `python3 tai-lieu/truy-vet/tao-ma-tran.py`. Không sửa tay. Nguồn: chú thích mã yêu cầu trong `src/` và `kiem-thu/`.

Tổng: **235** mã · có test nhắc tới: **86** · chưa có test: **149**.

| Mã yêu cầu | Tệp mã | Tệp test |
|---|---|---|
| ALM-ICD-07 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-ICD-23 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs | **CHƯA CÓ TEST** |
| ALM-ICD-33 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| ALM-SRS-01 | src/GiaoDien/AitoGSM.Web/src/pages/Alarms.tsx<br>src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-02 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-03 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs | **CHƯA CÓ TEST** |
| ALM-SRS-07 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs<br>src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-10 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-12 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-15 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-SRS-16 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-SRS-21 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs | **CHƯA CÓ TEST** |
| ALM-SRS-23 | src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | **CHƯA CÓ TEST** |
| ALM-SRS-25 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-30 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-31 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-33 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-35 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs | **CHƯA CÓ TEST** |
| ALM-SRS-36 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-40 | src/GiaoDien/AitoGSM.Web/src/pages/MapPage.tsx<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | **CHƯA CÓ TEST** |
| ALM-SRS-45 | src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | **CHƯA CÓ TEST** |
| ALM-SRS-48 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| ALM-SRS-49 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs<br>src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmWorker.cs | **CHƯA CÓ TEST** |
| ALM-SRS-50 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | **CHƯA CÓ TEST** |
| ALM-SRS-53 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-SRS-54 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| ALM-TC-001 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-002 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-005 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-006 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-007 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-009 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-012 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs<br>kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-015 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-016 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-017 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-018 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-019 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-021 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-025 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-027 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-029 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-030 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-033 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-034 | — | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-035 | src/MayChu/AitoGSM.Domain/Alarms/ThresholdEngine.cs | kiem-thu/AitoGSM.UnitTests/Alarms/ThresholdEngineTests.cs |
| ALM-TC-036 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs | **CHƯA CÓ TEST** |
| ALM-TC-037 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-040 | src/MayChu/AitoGSM.Infrastructure/Alarms/AlarmService.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | **CHƯA CÓ TEST** |
| ALM-TC-045 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-047 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-050 | src/MayChu/AitoGSM.Api/CanhBao/AlarmEndpoints.cs | **CHƯA CÓ TEST** |
| ALM-TC-051 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AlarmApiTests.cs |
| ALM-TC-056 | src/GiaoDien/AitoGSM.Web/src/pages/Alarms.tsx | **CHƯA CÓ TEST** |
| ANA-ICD-014 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| ANA-ICD-016 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ANA-ICD-023 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ANA-ICD-034 | src/MayChu/AitoGSM.Api/PhanTich/AnalyticsEndpoints.cs | **CHƯA CÓ TEST** |
| ANA-ICD-038 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ANA-SRS-001 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-003 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ANA-SRS-008 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-011 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-013 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-014 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AnalyticsApiTests.cs |
| ANA-SRS-020 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-022 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-025 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ANA-SRS-026 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-028 | src/MayChu/AitoGSM.Api/PhanTich/AnalyticsEndpoints.cs | **CHƯA CÓ TEST** |
| ANA-SRS-038 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-048 | src/MayChu/AitoGSM.Infrastructure/Analytics/AnalyticsService.cs | **CHƯA CÓ TEST** |
| ANA-SRS-051 | src/GiaoDien/AitoGSM.Web/src/pages/Analysis.tsx | **CHƯA CÓ TEST** |
| ANA-SRS-052 | src/GiaoDien/AitoGSM.Web/src/AnalysisChart.tsx | **CHƯA CÓ TEST** |
| ANA-SRS-059 | src/MayChu/AitoGSM.Api/PhanTich/AnalyticsEndpoints.cs | **CHƯA CÓ TEST** |
| ANA-SRS-060 | src/MayChu/AitoGSM.Api/PhanTich/AnalyticsEndpoints.cs | **CHƯA CÓ TEST** |
| ANA-SRS-061 | src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/AnalyticsApiTests.cs |
| ANA-SRS-065 | src/MayChu/AitoGSM.Domain/Analytics/AnalyticsMath.cs | **CHƯA CÓ TEST** |
| ICD-01 | src/DungChung/AitoGSM.Contracts/Ingestion/BatchReceipt.cs<br>src/DungChung/AitoGSM.Contracts/Ingestion/CanonicalReadingBatch.cs<br>src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs<br>src/Edge/AitoGSM.Collector.Core/Mapping/ObservationMapper.cs<br>src/MayChu/AitoGSM.Api/Access/ConfigEndpoints.cs<br>src/MayChu/AitoGSM.Api/Access/UserEndpoints.cs<br>… +4 | kiem-thu/AitoGSM.IntegrationTests/Devices/DeviceModelTests.cs<br>kiem-thu/AitoGSM.UnitTests/Ingestion/IngestionEvaluatorTests.cs |
| ICD-02 | src/MayChu/AitoGSM.Domain/Ingestion/IngestionEvaluator.cs<br>src/MayChu/AitoGSM.Infrastructure/DependencyInjection.cs<br>src/MayChu/AitoGSM.Infrastructure/Ingestion/IngestionService.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/Entities.cs<br>src/MayChu/AitoGSM.Infrastructure/TimeSeries/RawPersistenceService.cs | kiem-thu/AitoGSM.IntegrationTests/Ingestion/IngestionApiTests.cs<br>kiem-thu/AitoGSM.IntegrationTests/TimeSeries/RawPersistenceTests.cs<br>kiem-thu/AitoGSM.UnitTests/Ingestion/CanonicalHashTests.cs |
| ICD-03 | src/DungChung/AitoGSM.Contracts/Edge/EdgeContracts.cs<br>src/Edge/AitoGSM.Collector.Core/Adapters/Seneca/SenecaZ8Ai.cs<br>src/Edge/AitoGSM.Collector.Core/CollectorEngine.cs<br>src/Edge/AitoGSM.Collector.Core/Model.cs<br>src/Edge/AitoGSM.Collector.Core/Upload/PlatformClient.cs<br>src/MayChu/AitoGSM.Api/Access/UserEndpoints.cs<br>… +3 | kiem-thu/AitoGSM.Collector.Tests/SenecaZ8AiTests.cs |
| ICD-04 | src/DungChung/AitoGSM.Contracts/Edge/EdgeContracts.cs<br>src/DungChung/AitoGSM.Contracts/Ingestion/BatchReceipt.cs<br>src/DungChung/AitoGSM.Contracts/Ingestion/CanonicalReadingBatch.cs<br>src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs<br>src/MayChu/AitoGSM.Api/Ingestion/IngestionEndpoints.cs<br>src/MayChu/AitoGSM.Api/RateLimits.cs<br>… +7 | kiem-thu/AitoGSM.Collector.Tests/GeositerVwRtuTests.cs<br>kiem-thu/AitoGSM.IntegrationTests/Ingestion/IngestionApiTests.cs<br>kiem-thu/AitoGSM.IntegrationTests/TimeSeries/RawPersistenceTests.cs<br>kiem-thu/AitoGSM.UnitTests/Ingestion/IngestionEvaluatorTests.cs |
| ICD-004 | src/MayChu/AitoGSM.Infrastructure/Geo/GeoService.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesGeo.cs | **CHƯA CÓ TEST** |
| ICD-05 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| ICD-005 | src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| ICD-06 | src/DungChung/AitoGSM.Contracts/Ingestion/BatchReceipt.cs<br>src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs<br>src/GiaoDien/AitoGSM.Web/src/api.ts<br>src/MayChu/AitoGSM.Api/Access/UserAuth.cs<br>src/MayChu/AitoGSM.Api/Access/UserEndpoints.cs<br>src/MayChu/AitoGSM.Api/Ingestion/IngestionEndpoints.cs<br>… +4 | kiem-thu/AitoGSM.IntegrationTests/Access/AccessApiTests.cs |
| ICD-007 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesGeo.cs | **CHƯA CÓ TEST** |
| ICD-008 | src/MayChu/AitoGSM.Api/BanDo/BasemapEndpoints.cs<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesGeo.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| ICD-08 | src/DungChung/AitoGSM.Contracts/Ingestion/BatchReceipt.cs<br>src/MayChu/AitoGSM.Api/StoreUnavailableExceptionHandler.cs<br>src/MayChu/AitoGSM.Domain/Ingestion/IngestionEvaluator.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAccess.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/StoreFailures.cs<br>src/MayChu/AitoGSM.Infrastructure/TimeSeries/RawPersistenceService.cs | **CHƯA CÓ TEST** |
| ICD-11 | src/MayChu/AitoGSM.Infrastructure/Persistence/DeviceProfileSeed.cs | **CHƯA CÓ TEST** |
| ICD-011 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | **CHƯA CÓ TEST** |
| ICD-013 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | **CHƯA CÓ TEST** |
| ICD-014 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | **CHƯA CÓ TEST** |
| ICD-016 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisAnalysisTests.cs |
| ICD-018 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | **CHƯA CÓ TEST** |
| ICD-23 | src/Edge/AitoGSM.Collector.Core/Adapters/Seneca/SenecaZ8Ai.cs | **CHƯA CÓ TEST** |
| ICD-023 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisAnalysisTests.cs |
| ICD-27 | src/Edge/AitoGSM.Collector.Core/Modbus/Modbus.cs | **CHƯA CÓ TEST** |
| REQ-ARC-001 | src/GiaoDien/AitoGSM.Web/src/menus.ts | **CHƯA CÓ TEST** |
| REQ-ARC-002 | src/MayChu/AitoGSM.Api/Access/StationEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Edge/Menu05ApiTests.cs |
| REQ-ARC-007 | src/GiaoDien/AitoGSM.Web/src/ui.tsx | **CHƯA CÓ TEST** |
| REQ-DAT-001 | src/MayChu/AitoGSM.Infrastructure/TimeSeries/DataQueryService.cs | **CHƯA CÓ TEST** |
| REQ-DAT-012 | src/MayChu/AitoGSM.Api/DuLieu/DataEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-DAT-013 | src/MayChu/AitoGSM.Api/DuLieu/DataEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/DataApiTests.cs |
| REQ-ENG-002 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| REQ-ENG-003 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| REQ-ENG-004 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| REQ-ENG-005 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| REQ-ENG-006 | src/GiaoDien/AitoGSM.Web/src/i18n.ts<br>src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| REQ-ENG-007 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| REQ-ENG-008 | src/MayChu/AitoGSM.Api/KyThuat/EngineeringEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/EngineeringApiTests.cs<br>kiem-thu/AitoGSM.UnitTests/Engineering/EngineeringMethodsTests.cs |
| REQ-ENG-009 | — | kiem-thu/AitoGSM.IntegrationTests/TimeSeries/EngineeringApiTests.cs<br>kiem-thu/AitoGSM.UnitTests/Engineering/EngineeringMethodsTests.cs |
| REQ-ENG-010 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | kiem-thu/AitoGSM.UnitTests/Engineering/EngineeringMethodsTests.cs |
| REQ-ENG-012 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| REQ-ENG-013 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| REQ-ENG-014 | — | kiem-thu/AitoGSM.UnitTests/Engineering/CatalogMethodsTests.cs<br>kiem-thu/AitoGSM.UnitTests/Engineering/EngineeringMethodsTests.cs |
| REQ-MNT-001 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-006 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| REQ-MNT-008 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-010 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-012 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-018 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-021 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-023 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-024 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-029 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-MNT-030 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| REQ-MNT-032 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| REQ-MNT-033 | src/MayChu/AitoGSM.Infrastructure/Persistence/AitoDbContext.cs | **CHƯA CÓ TEST** |
| REQ-MNT-034 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| REQ-MNT-036 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesAlarm.cs | **CHƯA CÓ TEST** |
| REQ-ORG-004 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | kiem-thu/AitoGSM.IntegrationTests/Devices/DeviceModelTests.cs |
| REQ-ORG-009 | src/GiaoDien/AitoGSM.Web/src/i18n.ts | **CHƯA CÓ TEST** |
| REQ-PNT-001 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Access/PointApiTests.cs |
| REQ-PNT-003 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-PNT-004 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-PNT-005 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-PNT-006 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-PNT-007 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-PNT-008 | src/MayChu/AitoGSM.Api/Access/PointEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Access/PointApiTests.cs |
| REQ-PNT-009 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesGeo.cs | **CHƯA CÓ TEST** |
| REQ-STA-001 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/Menu05ApiTests.cs |
| REQ-STA-003 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-STA-004 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-STA-005 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDevice.cs | **CHƯA CÓ TEST** |
| REQ-STA-013 | src/MayChu/AitoGSM.Api/Access/UserEndpoints.cs<br>src/MayChu/AitoGSM.Domain/Ingestion/IngestionEvaluator.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/Entities.cs | kiem-thu/AitoGSM.IntegrationTests/Access/AccessApiTests.cs |
| REQ-SYS-002 | src/GiaoDien/AitoGSM.Web/src/pages/SystemPage.tsx | **CHƯA CÓ TEST** |
| REQ-SYS-005 | src/GiaoDien/AitoGSM.Web/src/pages/SystemPage.tsx<br>src/MayChu/AitoGSM.Api/Access/OrgEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Access/OrgApiTests.cs |
| REQ-SYS-006 | — | kiem-thu/AitoGSM.IntegrationTests/Access/OrgApiTests.cs |
| REQ-SYS-007 | src/MayChu/AitoGSM.Api/Access/OrgEndpoints.cs | **CHƯA CÓ TEST** |
| REQ-SYS-008 | src/MayChu/AitoGSM.Api/Access/MfaEndpoints.cs<br>src/MayChu/AitoGSM.Infrastructure/Access/MfaService.cs | kiem-thu/AitoGSM.IntegrationTests/Access/MfaApiTests.cs |
| REQ-SYS-009 | — | kiem-thu/AitoGSM.IntegrationTests/Access/OrgApiTests.cs |
| REQ-SYS-010 | src/MayChu/AitoGSM.Api/Access/OrgEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Access/OrgApiTests.cs<br>kiem-thu/AitoGSM.IntegrationTests/Edge/Menu05ApiTests.cs |
| REQ-SYS-016 | src/GiaoDien/AitoGSM.Web/src/i18n.ts | **CHƯA CÓ TEST** |
| REQ-SYS-017 | src/MayChu/AitoGSM.Api/Access/OrgEndpoints.cs | **CHƯA CÓ TEST** |
| SE-ICD-004 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-ICD-005 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| SE-ICD-008 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-ICD-009 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-ICD-011 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-ICD-021 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/SensorProfileSeed.cs | **CHƯA CÓ TEST** |
| SE-ICD-030 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-SRS-004 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs | **CHƯA CÓ TEST** |
| SE-SRS-011 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| SE-SRS-019 | src/MayChu/AitoGSM.Domain/Engineering/EngineeringMethods.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesEngineering.cs | **CHƯA CÓ TEST** |
| SE-SRS-036 | — | kiem-thu/AitoGSM.UnitTests/Engineering/SensorEngineR01VectorTests.cs |
| SE-SRS-037 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| SE-SRS-046 | src/MayChu/AitoGSM.Infrastructure/Engineering/EngineeringService.cs | **CHƯA CÓ TEST** |
| SE-SRS-050 | — | kiem-thu/AitoGSM.UnitTests/Engineering/SensorEngineR01VectorTests.cs |
| SE-SRS-052 | — | kiem-thu/AitoGSM.UnitTests/Engineering/SensorEngineR01VectorTests.cs |
| SRS-002 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-003 | src/MayChu/AitoGSM.Api/BanDo/BasemapEndpoints.cs<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-005 | src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | **CHƯA CÓ TEST** |
| SRS-007 | src/GiaoDien/AitoGSM.Web/src/pages/MapAdmin.tsx<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-07 | src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs<br>src/MayChu/AitoGSM.Domain/Access/Capabilities.cs | **CHƯA CÓ TEST** |
| SRS-009 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisAnalysisTests.cs<br>kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-10 | src/MayChu/AitoGSM.Infrastructure/Persistence/DeviceProfileSeed.cs | **CHƯA CÓ TEST** |
| SRS-012 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-014 | src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | **CHƯA CÓ TEST** |
| SRS-14 | src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs | **CHƯA CÓ TEST** |
| SRS-15 | src/Edge/AitoGSM.Collector.Core/Adapters/Geositer/VwRtu.cs | kiem-thu/AitoGSM.Collector.Tests/GeositerVwRtuTests.cs |
| SRS-016 | src/GiaoDien/AitoGSM.Web/src/pages/MapPage.tsx | **CHƯA CÓ TEST** |
| SRS-017 | src/GiaoDien/AitoGSM.Web/src/pages/MapAdmin.tsx<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs<br>src/MayChu/AitoGSM.Api/BanDo/ImportParser.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesGeo.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-019 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs<br>src/MayChu/AitoGSM.Api/BanDo/GisEndpoints.cs | **CHƯA CÓ TEST** |
| SRS-020 | src/GiaoDien/AitoGSM.Web/src/pages/MapAnalysis.tsx | **CHƯA CÓ TEST** |
| SRS-022 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisAnalysisTests.cs |
| SRS-024 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| SRS-26 | src/Edge/AitoGSM.Collector.Core/Adapters/Seneca/SenecaZ8Ai.cs<br>src/MayChu/AitoGSM.Domain/Gateway/GatewayEnvelope.cs | **CHƯA CÓ TEST** |
| SRS-028 | src/GiaoDien/AitoGSM.Web/src/pages/MapAdmin.tsx | **CHƯA CÓ TEST** |
| SRS-38 | src/Edge/AitoGSM.Collector.Core/Modbus/Modbus.cs | **CHƯA CÓ TEST** |
| SRS-40 | src/Edge/AitoGSM.Collector.Core/Modbus/Modbus.cs | **CHƯA CÓ TEST** |
| SRS-45 | src/Edge/AitoGSM.Collector.Core/Adapters/Seneca/SenecaZ8Ai.cs | **CHƯA CÓ TEST** |
| SRS-47 | src/Edge/AitoGSM.Collector.Core/Adapters/Seneca/SenecaZ8Ai.cs | **CHƯA CÓ TEST** |
| SRS-047 | src/GiaoDien/AitoGSM.Web/src/pages/MapPage.tsx | **CHƯA CÓ TEST** |
| SRS-48 | src/Edge/AitoGSM.Collector.Core/Model.cs | **CHƯA CÓ TEST** |
| SRS-055 | src/MayChu/AitoGSM.Api/BanDo/AnalysisEndpoints.cs | **CHƯA CÓ TEST** |
| SRS-DEV-04 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesCamera.cs | **CHƯA CÓ TEST** |
| SRS-NET-03 | src/Edge/AitoGSM.Collector.Core/Camera/CameraConnector.cs | **CHƯA CÓ TEST** |
| SRS-PERF-01 | src/MayChu/AitoGSM.Domain/Camera/CameraCore.cs | **CHƯA CÓ TEST** |
| SRS-PERF-03 | src/MayChu/AitoGSM.Infrastructure/Camera/CameraVideo.cs | **CHƯA CÓ TEST** |
| SRS-SEC-01 | src/MayChu/AitoGSM.Infrastructure/Camera/CameraTunnels.cs | **CHƯA CÓ TEST** |
| SRS-SEC-02 | src/DungChung/AitoGSM.Contracts/Camera/CameraContracts.cs | **CHƯA CÓ TEST** |
| SRS-SEC-03 | src/MayChu/AitoGSM.Infrastructure/Camera/CameraVideo.cs | **CHƯA CÓ TEST** |
| SRS-SEC-04 | src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesCamera.cs | **CHƯA CÓ TEST** |
| SRS-UX-02 | src/GiaoDien/AitoGSM.Web/src/pages/camera/CamWizard.tsx | **CHƯA CÓ TEST** |
| SRS-UX-10 | src/GiaoDien/AitoGSM.Web/src/camera.ts | **CHƯA CÓ TEST** |
| SRS-VID-03 | src/GiaoDien/AitoGSM.Web/src/pages/camera/CameraPanel.tsx<br>src/MayChu/AitoGSM.Domain/Camera/CameraCore.cs<br>src/MayChu/AitoGSM.Infrastructure/Camera/CameraDevice.cs | **CHƯA CÓ TEST** |
| SRS-VID-04 | src/Edge/AitoGSM.Collector.Core/Camera/CameraConnector.cs<br>src/Edge/AitoGSM.Collector/CameraHost.cs<br>src/MayChu/AitoGSM.Infrastructure/Camera/CameraWorkers.cs | **CHƯA CÓ TEST** |
| TC-01 | src/MayChu/AitoGSM.Domain/DamSafe/Fem/Section2D.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/ThermoMech.cs<br>src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeAnalysis.cs<br>src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeWorkers.cs | kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-02 | src/MayChu/AitoGSM.Domain/DamSafe/Evidence.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/ThermoMech.cs | kiem-thu/AitoGSM.UnitTests/DamSafe/DamHstEvidenceTests.cs<br>kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-03 | src/GiaoDien/AitoGSM.Web/src/lang/en.ts<br>src/GiaoDien/AitoGSM.Web/src/pages/damsafe/DsConfig.tsx<br>src/MayChu/AitoGSM.Domain/DamSafe/Fem/Section2D.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/Stability.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/ThermoMech.cs<br>src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeAnalysis.cs | kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-04 | src/MayChu/AitoGSM.Domain/DamSafe/Seepage.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/ThermoMech.cs | kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-5 | — | kiem-thu/AitoGSM.UnitTests/Tools/PlanNetHhmapsTests.cs |
| TC-05 | src/CongCu/AitoGSM.GiaLap/DemoModel.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/ThermoMech.cs | **CHƯA CÓ TEST** |
| TC-06 | src/MayChu/AitoGSM.Api/Access/ConfigEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Hardening/HardeningTests.cs<br>kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-07 | src/MayChu/AitoGSM.Api/Access/ConfigEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Hardening/HardeningTests.cs<br>kiem-thu/AitoGSM.UnitTests/Ingestion/IngestionEvaluatorTests.cs |
| TC-08 | src/CongCu/AitoGSM.GiaLap/DemoModel.cs<br>src/MayChu/AitoGSM.Domain/DamSafe/Anomaly.cs | kiem-thu/AitoGSM.UnitTests/DamSafe/SeepageStabilityTests.cs |
| TC-09 | src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeEvents.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDamSafe.cs | **CHƯA CÓ TEST** |
| TC-11 | src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeEvents.cs | **CHƯA CÓ TEST** |
| TC-12 | src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeEvents.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDamSafe.cs | **CHƯA CÓ TEST** |
| TC-14 | src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeNotifier.cs<br>src/MayChu/AitoGSM.Infrastructure/Persistence/EntitiesDamSafe.cs | **CHƯA CÓ TEST** |
| TC-15 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs<br>kiem-thu/AitoGSM.UnitTests/DamSafe/DamHstEvidenceTests.cs |
| TC-16 | — | kiem-thu/AitoGSM.IntegrationTests/BanDo/GisApiTests.cs |
| TC-19 | src/MayChu/AitoGSM.Infrastructure/DamSafe/DamSafeEvents.cs | **CHƯA CÓ TEST** |
| TC-MNT-02 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-04 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-06 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-10 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-28 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-30 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-32 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-33 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-39 | — | kiem-thu/AitoGSM.IntegrationTests/Edge/MaintenanceApiTests.cs |
| TC-MNT-43 | src/GiaoDien/AitoGSM.Web/src/pages/Maintenance.tsx | **CHƯA CÓ TEST** |
| TC-MNT-44 | src/MayChu/AitoGSM.Api/BaoTri/MaintenanceEndpoints.cs | **CHƯA CÓ TEST** |
