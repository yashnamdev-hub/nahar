-- ============================================================================
-- Migration: V042__create_missing_hangfire_indexes.sql
-- Description: Creates essential nonclustered indexes on HangFire schema tables.
--              Resolves SQL Server Error 8622:
--              "Query processor could not produce a query plan because of the hints
--               defined in this query. Resubmit the query without specifying any hints
--               and without using SET FORCEPLAN."
--              caused by Hangfire's ExpirationManager queries using WITH (FORCESEEK)
--              against ExpireAt columns.
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_AggregatedCounter_ExpireAt' AND object_id = OBJECT_ID('[HangFire].[AggregatedCounter]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_AggregatedCounter_ExpireAt] 
        ON [HangFire].[AggregatedCounter] ([ExpireAt] ASC) 
        WHERE ([ExpireAt] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Hash_ExpireAt' AND object_id = OBJECT_ID('[HangFire].[Hash]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Hash_ExpireAt] 
        ON [HangFire].[Hash] ([ExpireAt] ASC) 
        WHERE ([ExpireAt] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Job_ExpireAt' AND object_id = OBJECT_ID('[HangFire].[Job]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Job_ExpireAt] 
        ON [HangFire].[Job] ([ExpireAt] ASC) 
        INCLUDE ([StateName]) 
        WHERE ([ExpireAt] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Job_StateName' AND object_id = OBJECT_ID('[HangFire].[Job]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Job_StateName] 
        ON [HangFire].[Job] ([StateName] ASC) 
        WHERE ([StateName] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_List_ExpireAt' AND object_id = OBJECT_ID('[HangFire].[List]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_List_ExpireAt] 
        ON [HangFire].[List] ([ExpireAt] ASC) 
        WHERE ([ExpireAt] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Server_LastHeartbeat' AND object_id = OBJECT_ID('[HangFire].[Server]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Server_LastHeartbeat] 
        ON [HangFire].[Server] ([LastHeartbeat] ASC);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Set_ExpireAt' AND object_id = OBJECT_ID('[HangFire].[Set]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Set_ExpireAt] 
        ON [HangFire].[Set] ([ExpireAt] ASC) 
        WHERE ([ExpireAt] IS NOT NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_Set_Score' AND object_id = OBJECT_ID('[HangFire].[Set]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_Set_Score] 
        ON [HangFire].[Set] ([Key] ASC, [Score] ASC);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HangFire_State_CreatedAt' AND object_id = OBJECT_ID('[HangFire].[State]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_HangFire_State_CreatedAt] 
        ON [HangFire].[State] ([CreatedAt] ASC);
END
GO

-- Update statistics so SQL Server query optimizer immediately recognizes the new indexes
UPDATE STATISTICS [HangFire].[AggregatedCounter];
UPDATE STATISTICS [HangFire].[Hash];
UPDATE STATISTICS [HangFire].[Job];
UPDATE STATISTICS [HangFire].[List];
UPDATE STATISTICS [HangFire].[Server];
UPDATE STATISTICS [HangFire].[Set];
UPDATE STATISTICS [HangFire].[State];
GO
