namespace Terrasoft.Configuration
{

	using System;
	using System.Collections.Generic;
	using System.Collections.ObjectModel;
	using System.Globalization;
	using Terrasoft.Common;
	using Terrasoft.Core;
	using Terrasoft.Core.Configuration;

	#region Class: UsrMCITEffectiveConfigurationServiceSchema

	/// <exclude/>
	public class UsrMCITEffectiveConfigurationServiceSchema : Terrasoft.Core.SourceCodeSchema
	{

		#region Constructors: Public

		public UsrMCITEffectiveConfigurationServiceSchema(SourceCodeSchemaManager sourceCodeSchemaManager)
			: base(sourceCodeSchemaManager) {
		}

		public UsrMCITEffectiveConfigurationServiceSchema(UsrMCITEffectiveConfigurationServiceSchema source)
			: base( source) {
		}

		#endregion

		#region Methods: Protected

		protected override void InitializeProperties() {
			base.InitializeProperties();
			UId = new Guid("97331df3-e1d4-4d7c-9930-814e4017f0ff");
			Name = "UsrMCITEffectiveConfigurationService";
			ParentSchemaUId = new Guid("50e3acc0-26fc-4237-a095-849a1d534bd3");
			CreatedInPackageId = new Guid("0a07faf7-f6e2-439e-ab7c-961d7c56566e");
			ZipBody = new byte[] { 31,139,8,0,0,0,0,0,4,0,133,80,193,106,194,64,16,189,11,254,195,226,73,65,246,3,42,61,168,181,197,66,180,152,136,135,210,195,154,76,236,210,100,55,221,153,68,66,233,191,119,55,110,77,44,69,7,193,236,155,55,111,222,188,18,165,58,176,176,70,130,124,210,239,149,157,39,15,193,84,50,134,64,39,144,93,235,241,105,76,178,18,36,181,186,74,219,193,254,220,143,192,24,129,58,37,135,242,185,206,243,102,184,223,83,34,7,44,68,12,29,202,92,171,84,30,74,211,172,96,95,253,30,179,245,234,181,109,147,140,136,233,205,195,83,44,86,64,86,177,176,244,189,204,36,213,27,248,44,165,129,28,20,225,176,251,112,190,216,61,187,49,226,88,220,3,201,200,239,41,202,125,38,99,22,103,2,145,109,209,4,243,101,180,72,83,112,81,192,133,97,239,147,221,177,153,64,248,125,249,43,26,203,235,2,78,212,63,183,52,77,155,207,82,85,250,3,134,1,208,187,78,172,223,193,203,58,140,6,99,230,60,1,210,163,54,185,32,139,91,106,0,136,226,0,39,136,63,163,86,227,86,203,213,198,166,171,21,194,141,33,54,211,73,29,82,157,193,5,229,140,242,157,17,69,209,198,209,137,228,169,148,137,91,163,179,202,73,174,224,232,125,14,155,78,236,111,92,38,163,110,8,174,12,80,105,212,173,52,51,139,106,195,255,221,112,169,231,106,139,96,172,128,114,82,238,174,118,253,152,61,8,130,72,230,192,87,250,56,154,180,179,223,167,79,251,103,127,63,210,153,240,207,34,3,0,0 };
		}

		#endregion

		#region Methods: Public

		public override void GetParentRealUIds(Collection<Guid> realUIds) {
			base.GetParentRealUIds(realUIds);
			realUIds.Add(new Guid("97331df3-e1d4-4d7c-9930-814e4017f0ff"));
		}

		#endregion

	}

	#endregion

}

