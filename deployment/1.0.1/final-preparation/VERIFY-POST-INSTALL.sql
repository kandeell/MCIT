/* Destination post-install read-only verification. Run only on an authorized destination. */
SELECT Name,UId,Type,ProjectPath,Version FROM SysPackage WHERE Name IN ('UsrMCIT','UsrMCITUsrMCITPortal');
SELECT Name,Code,Version,RequiredPlatformVersion FROM SysInstalledApp WHERE Code='UsrMCITUsrMCITPortal';
SELECT s.Code,v.BooleanValue,v.IntegerValue FROM SysSettings s LEFT JOIN SysSettingsValue v ON v.SysSettingsId=s.Id WHERE s.Code LIKE 'UsrMCIT%';
SELECT Id,Name FROM UsrPointTransactionType WHERE Id IN ('a73d30e6-e5e0-4ddb-a62c-ca1a29eb2bf9','cce3062d-a79e-4adb-bafe-f731ca2b3340','d453d044-57bc-46ce-87fa-90e640b2e6f8');
SELECT OBJECT_NAME(object_id) TableName,name,is_unique,is_disabled,filter_definition FROM sys.indexes WHERE name IN ('UX_MCIT_Expiry_Restoration','UX_MCITTerminationConfirmation_Activity','UX_MCITTerminationConfirmation_Request');
SELECT name FROM sys.tables WHERE name IN ('UsrMCITResizeRecovery','UsrMCITResizeRecoveryEvidence');
SELECT m.Code,m.Caption,s.Name SectionPage FROM SysModule m LEFT JOIN SysSchema s ON s.UId=m.SectionSchemaUId WHERE m.Code LIKE 'Usr%';
