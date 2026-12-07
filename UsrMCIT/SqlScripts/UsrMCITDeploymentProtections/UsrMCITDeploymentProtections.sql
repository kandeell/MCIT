/* Existing Realese database protections, packaged for SQL Server. No business rows are modified. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.UsrPointTransaction',N'U') IS NULL
 THROW 51600, 'Required table UsrPointTransaction is missing.',1;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.UsrPointTransaction') AND name=N'UX_MCIT_Expiry_Restoration')
 CREATE UNIQUE INDEX [UX_MCIT_Expiry_Restoration] ON dbo.[UsrPointTransaction]([UsrOriginTransactionId]) WHERE ([UsrTransactionTypeId]='D453D044-57BC-46CE-87FA-90E640B2E6F8' AND [UsrOriginTransactionId] IS NOT NULL);
IF NOT EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'dbo.UsrPointTransaction') AND i.name=N'UX_MCIT_Expiry_Restoration' AND i.is_unique=1 AND i.is_disabled=0 AND i.has_filter=1 AND ic.key_ordinal=1 AND c.name=N'UsrOriginTransactionId' AND (SELECT COUNT(*) FROM sys.index_columns k WHERE k.object_id=i.object_id AND k.index_id=i.index_id AND k.key_ordinal>0)=1 AND REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition,N' ',N''),N'[',N''),N']',N''),N'(',N''),N')',N''),CHAR(9),N'')=N'UsrTransactionTypeId=''D453D044-57BC-46CE-87FA-90E640B2E6F8''ANDUsrOriginTransactionIdISNOTNULL')
 THROW 51601, 'Existing index UX_MCIT_Expiry_Restoration does not provide the required protection; review before installation.',1;

IF OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation',N'U') IS NULL
 THROW 51600, 'Required table UsrMCITTerminationConfirmation is missing.',1;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation') AND name=N'UX_MCITTerminationConfirmation_Activity')
 CREATE UNIQUE INDEX [UX_MCITTerminationConfirmation_Activity] ON dbo.[UsrMCITTerminationConfirmation]([UsrActivityId]) WHERE ([UsrActivityId] IS NOT NULL);
IF NOT EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation') AND i.name=N'UX_MCITTerminationConfirmation_Activity' AND i.is_unique=1 AND i.is_disabled=0 AND i.has_filter=1 AND ic.key_ordinal=1 AND c.name=N'UsrActivityId' AND (SELECT COUNT(*) FROM sys.index_columns k WHERE k.object_id=i.object_id AND k.index_id=i.index_id AND k.key_ordinal>0)=1 AND REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition,N' ',N''),N'[',N''),N']',N''),N'(',N''),N')',N''),CHAR(9),N'')=N'UsrActivityIdISNOTNULL')
 THROW 51601, 'Existing index UX_MCITTerminationConfirmation_Activity does not provide the required protection; review before installation.',1;

IF OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation',N'U') IS NULL
 THROW 51600, 'Required table UsrMCITTerminationConfirmation is missing.',1;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation') AND name=N'UX_MCITTerminationConfirmation_Request')
 CREATE UNIQUE INDEX [UX_MCITTerminationConfirmation_Request] ON dbo.[UsrMCITTerminationConfirmation]([UsrRequestId]) WHERE ([UsrRequestId] IS NOT NULL AND ([UsrState] IN ('Pending', 'Confirmed', 'Processed')));
IF NOT EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'dbo.UsrMCITTerminationConfirmation') AND i.name=N'UX_MCITTerminationConfirmation_Request' AND i.is_unique=1 AND i.is_disabled=0 AND i.has_filter=1 AND ic.key_ordinal=1 AND c.name=N'UsrRequestId' AND (SELECT COUNT(*) FROM sys.index_columns k WHERE k.object_id=i.object_id AND k.index_id=i.index_id AND k.key_ordinal>0)=1 AND REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition,N' ',N''),N'[',N''),N']',N''),N'(',N''),N')',N''),CHAR(9),N'')=N'UsrRequestIdISNOTNULLANDUsrStateIN''Pending'',''Confirmed'',''Processed''')
 THROW 51601, 'Existing index UX_MCITTerminationConfirmation_Request does not provide the required protection; review before installation.',1;
