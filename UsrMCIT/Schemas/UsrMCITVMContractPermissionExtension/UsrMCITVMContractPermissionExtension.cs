using System;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Factories;
using Terrasoft.Core.RecordPermissionExtension;

namespace Terrasoft.Configuration
{
    [DefaultBinding(typeof(IReadRecordPermissionExtension),
        Name = BindingName)]
    [DefaultBinding(typeof(IEditRecordPermissionExtension),
        Name = BindingName)]
    [DefaultBinding(typeof(IDeleteRecordPermissionExtension),
        Name = BindingName)]

    public sealed class UsrMCITVMContractPermissionExtension :
        IReadRecordPermissionExtension,
        IEditRecordPermissionExtension,
        IDeleteRecordPermissionExtension
    {
        public const string BindingName = "MCITVMContractScope";

        public QueryCondition GetReadRightCondition(
            UserConnection uc,
            PermissionExtensionContext context)
        {
            return BuildScopedCondition(uc, context);
        }

        public QueryCondition GetEditRightCondition(
            UserConnection uc,
            PermissionExtensionContext context)
        {
            return BuildScopedCondition(uc, context);
        }

        public QueryCondition GetDeleteRightCondition(
            UserConnection uc,
            PermissionExtensionContext context)
        {
            return BuildScopedCondition(uc, context);
        }

        private static QueryCondition DenyAll()
        {
            var condition = new QueryCondition
            {
                LeftExpression = Column.Parameter(1)
            };

            condition.IsEqual(Column.Parameter(0));

            return condition;
        }

        private static QueryCondition BuildScopedCondition(
            UserConnection uc,
            PermissionExtensionContext context)
        {
            if (uc == null || uc.CurrentUser == null)
                return DenyAll();

            if (context == null ||
                String.IsNullOrWhiteSpace(context.SchemaName))
                return DenyAll();

            var authorizedVmQuery =
                UsrMCITDataScopeRuntime.BuildAuthorizedVmQuery(uc);

            if (authorizedVmQuery == null)
                return DenyAll();

            var condition = new QueryCondition
            {
                LeftExpression = Column.SourceColumn(
                    context.SchemaName,
                    "Id")
            };

            condition.In(authorizedVmQuery);

            return condition;
        }
    }
}