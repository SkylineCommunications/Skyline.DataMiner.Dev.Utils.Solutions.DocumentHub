namespace DevPack.Tests.API
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Linq;
	using FluentAssertions;
	using Moq;
	using Skyline.DataMiner.Net;
	using Skyline.DataMiner.Solutions.DocumentHub.API;
	using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;
	using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient.Exceptions;
	using Skyline.DataMiner.Solutions.DocumentHub.API.StorageHandlers;
	using Skyline.DataMiner.Solutions.DocumentHub.API.StorageHandlers.DTOs;
	using Skyline.DataMiner.Solutions.DocumentHub.SDM.Helpers;
	using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;
	using Skyline.DataMiner.Solutions.DocumentHub.Tests.Setup;

	[TestClass]
	public class Files_ReplaceFile_Tests
	{
		private static readonly DateTime OriginalCreation = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
		private static readonly DateTime SourceModification = new DateTime(2024, 6, 7, 8, 9, 10, DateTimeKind.Utc);

		private string workspace = null!;
		private string publicRoot = null!;
		private LocalHandler handler = null!;
		private IConnection connection = null!;
		private Files files = null!;

		[TestInitialize]
		public void Initialize()
		{
			this.workspace = Path.Combine(Path.GetTempPath(), "DocumentHubReplace_" + Guid.NewGuid().ToString("N"));
			this.publicRoot = Path.Combine(this.workspace, "Webpages", "Public");
			Directory.CreateDirectory(this.publicRoot);
			this.handler = new LocalHandler(this.publicRoot);
			this.connection = ConnectionHelper.CreateConnection();
			this.files = new Files(this.connection, (_, __) => this.handler);
		}

		[TestCleanup]
		public void Cleanup()
		{
			Directory.Delete(this.workspace, true);
		}

		[TestMethod]
		public void LocalReplace_ChangesContentButKeepsCreationTimeLikeWindows()
		{
			var stored = this.CreateStoredFile(@"docs\report.md", "lifecycle: draft");
			var source = this.CreateSource("report.md", "lifecycle: approved");

			var path = this.handler.ReplaceFile(new WebFileReplaceData { Bucket = Bucket("docs"), Directory = "docs", Name = "report.md", FilePath = source });

			path.Should().Be("/Public/docs/report.md");
			File.ReadAllText(stored).Should().Be("lifecycle: approved");
			File.GetCreationTimeUtc(stored).Should().Be(OriginalCreation);
			File.GetLastWriteTimeUtc(stored).Should().Be(SourceModification);
			Directory.GetFiles(Path.Combine(this.publicRoot, "docs")).Should().ContainSingle("no temporary file may remain");

			var listed = this.handler.ReadFiles(new WebFileReadData { Bucket = Bucket("docs") }).Should().ContainSingle().Subject;
			listed.GetCreatedAt().Should().Be(OriginalCreation);
			listed.GetModifiedAt().Should().Be(SourceModification);
		}

		[TestMethod]
		public void LocalReplace_MissingStoredFile_ThrowsWithoutCreatingIt()
		{
			var source = this.CreateSource("report.md", "new");

			Action replace = () => this.handler.ReplaceFile(new WebFileReplaceData { Bucket = Bucket("docs"), Directory = "docs", Name = "report.md", FilePath = source });

			replace.Should().Throw<FileNotFoundException>();
			File.Exists(Path.Combine(this.publicRoot, @"docs\report.md")).Should().BeFalse();
		}

		[TestMethod]
		public void LocalReplace_FileOfAnotherBucket_IsRejected()
		{
			var stored = this.CreateStoredFile(@"other\report.md", "other bucket");
			var source = this.CreateSource("report.md", "new");

			Action replace = () => this.handler.ReplaceFile(new WebFileReplaceData { Bucket = Bucket("docs"), Directory = "other", Name = "report.md", FilePath = source });

			replace.Should().Throw<ArgumentException>();
			File.ReadAllText(stored).Should().Be("other bucket");
		}

		[TestMethod]
		public void UploadFile_SameNameAndExtensionIgnoringCase_ThrowsFileAlreadyExists()
		{
			var bucket = this.StoreBucket("docs");
			this.CreateStoredFile(@"docs\REPORT.MD", "existing");
			var source = this.CreateSource("report.md", "new");

			Action upload = () => this.files.UploadFile(bucket, source);

			upload.Should().Throw<FileAlreadyExistsException>()
				.Which.FileName.Should().Be("report.md");
			File.ReadAllText(Path.Combine(this.publicRoot, @"docs\REPORT.MD")).Should().Be("existing");
		}

		[TestMethod]
		public void UploadFile_SameNameWithOtherExtension_IsADifferentFile()
		{
			var bucket = this.StoreBucket("docs");
			this.CreateStoredFile(@"docs\report.pdf", "pdf");
			var source = this.CreateSource("report.md", "markdown");

			this.files.UploadFile(bucket, source);

			File.ReadAllText(Path.Combine(this.publicRoot, @"docs\report.md")).Should().Be("markdown");
			File.ReadAllText(Path.Combine(this.publicRoot, @"docs\report.pdf")).Should().Be("pdf");
		}

		[TestMethod]
		public void ReplaceFile_ByName_ReplacesTheFileAnUploadWouldConflictWith()
		{
			var bucket = this.StoreBucket("docs");
			var stored = this.CreateStoredFile(@"docs\report.md", "old");
			var source = this.CreateSource("revision-2.md", "new");

			this.files.ReplaceFile(bucket, source, "report");

			File.ReadAllText(stored).Should().Be("new");
			File.GetCreationTimeUtc(stored).Should().Be(OriginalCreation);
		}

		[TestMethod]
		public void ReplaceFile_ByName_WhenNothingToReplace_ThrowsFileNotFound()
		{
			var bucket = this.StoreBucket("docs");
			this.CreateStoredFile(@"docs\report.pdf", "pdf");
			var source = this.CreateSource("report.md", "new");

			Action replace = () => this.files.ReplaceFile(bucket, source);

			replace.Should().Throw<FileNotFoundException>();
			File.Exists(Path.Combine(this.publicRoot, @"docs\report.md")).Should().BeFalse();
		}

		[TestMethod]
		public void ReplaceFile_ListedNestedFile_KeepsItsLocation()
		{
			var bucket = this.StoreBucket("docs");
			var nested = this.CreateStoredFile(@"docs\2026\report.md", "nested");
			var root = this.CreateStoredFile(@"docs\report.md", "root");
			var listed = this.files.ReadFiles(bucket).Single(f => f.GetFilePath() == nested);
			var source = this.CreateSource("report.md", "new");

			this.files.ReplaceFile(bucket, listed, source);

			File.ReadAllText(nested).Should().Be("new");
			File.ReadAllText(root).Should().Be("root");
		}

		[TestMethod]
		public void ReplaceFile_ListedFileWithOtherExtension_IsRejected()
		{
			var bucket = this.StoreBucket("docs");
			var stored = this.CreateStoredFile(@"docs\report.pdf", "pdf");
			var listed = this.files.ReadFiles(bucket).Single();
			var source = this.CreateSource("report.md", "markdown");

			Action replace = () => this.files.ReplaceFile(bucket, listed, source);

			replace.Should().Throw<ArgumentException>().WithMessage("*extensions differ*");
			File.ReadAllText(stored).Should().Be("pdf");
		}

		[TestMethod]
		public void ReplaceFile_StorageWithoutReplaceSupport_IsRejected()
		{
			var bucket = this.StoreBucket("docs");
			var storage = new Mock<IStorageHandler>(MockBehavior.Strict);
			var api = new Files(this.connection, (_, __) => storage.Object);
			var source = this.CreateSource("report.md", "new");

			Action replace = () => api.ReplaceFile(bucket, source);

			replace.Should().Throw<InvalidOperationException>().WithMessage("*not supported*");
		}

		[TestMethod]
		public void ReplaceFile_MissingFileBehindAProxyHandler_ThrowsFileNotFoundBeforeReplacing()
		{
			var bucket = this.StoreBucket("docs");
			var storage = new Mock<IStorageHandler>(MockBehavior.Strict);
			storage.Setup(s => s.FileExists(It.Is<WebFileExistsData>(d => d.Directory == "docs" && d.Name == "report.md"))).Returns(false);
			var replaceable = storage.As<IReplaceableStorageHandler>();
			var api = new Files(this.connection, (_, __) => storage.Object);
			var source = this.CreateSource("report.md", "new");

			Action replace = () => api.ReplaceFile(bucket, source);

			replace.Should().Throw<FileNotFoundException>();
			replaceable.Verify(r => r.ReplaceFile(It.IsAny<ReplaceData>()), Times.Never);
		}

		[TestMethod]
		public void LocalUpload_NeverOverwritesAFileCreatedAfterTheExistenceCheck()
		{
			var stored = this.CreateStoredFile(@"docs\report.md", "existing");
			var source = this.CreateSource("report.md", "new");

			Action upload = () => this.handler.UploadFile(new WebFileUploadData { Bucket = Bucket("docs"), FilePath = source, Name = "report.md" });

			upload.Should().Throw<FileAlreadyExistsException>();
			File.ReadAllText(stored).Should().Be("existing");
		}

		[TestMethod]
		public void ReplaceFile_SharePointFileWithUnknownFolder_IsRejectedInsteadOfTargetingTheRoot()
		{
			var bucket = this.StoreBucket("docs");
			var storage = new Mock<IStorageHandler>(MockBehavior.Strict);
			storage.As<IReplaceableStorageHandler>();
			var api = new Files(this.connection, (_, __) => storage.Object);
			var searchHit = new Skyline.DataMiner.Solutions.DocumentHub.API.FileAdapters.DriveItemAdapter
			{
				DriveItem = new Skyline.DataMiner.Solutions.DocumentHub.API.StorageHandlers.Graph.Generated.Models.DriveItem { Id = "item", Name = "report.md" },
			};
			var source = this.CreateSource("report.md", "new");

			Action replace = () => api.ReplaceFile(bucket, searchHit, source);

			replace.Should().Throw<ArgumentException>().WithMessage("*folder*unknown*");
		}

		[TestMethod]
		public void ReplaceFile_ByNameOnDomBucket_RequiresTheDomOverload()
		{
			var bucket = new DocumentBucket { Identifier = Guid.NewGuid().ToString(), Name = "DOM", StorageType = StorageType.DOM };
			new DocumentHubApiHelper(this.connection).DocumentBuckets.Create(bucket);
			var source = this.CreateSource("report.md", "new");

			Action replace = () => this.files.ReplaceFile(bucket, source);

			replace.Should().Throw<InvalidOperationException>().WithMessage("*DOM storage*");
		}

		[TestMethod]
		public void DomAttachment_IsResolvedLikeWindowsNames()
		{
			DomAttachmentsHandler.FindAttachment(new[] { "Report.pdf", "Report.MD" }, "report.md").Should().Be("Report.MD");

			Action missing = () => DomAttachmentsHandler.FindAttachment(new[] { "report.pdf" }, "report.md");
			missing.Should().Throw<FileNotFoundException>();
		}

		[TestMethod]
		public void DomAttachmentReplace_SwapsContentUnderTheStoredName()
		{
			var attachments = new Dictionary<string, byte[]> { ["Report.md"] = new byte[] { 1 } };

			DomAttachmentsHandler.ReplaceAttachment(
				"Report.md",
				new byte[] { 2 },
				n => attachments[n],
				n => attachments.Remove(n),
				(n, b) => attachments.Add(n, b));

			attachments.Should().ContainKey("Report.md").WhoseValue.Should().Equal(2);
		}

		[TestMethod]
		public void DomAttachmentReplace_WhenAddingFails_RestoresPreviousContent()
		{
			var attachments = new Dictionary<string, byte[]> { ["report.md"] = new byte[] { 1 } };
			var failures = 1;

			Action replace = () => DomAttachmentsHandler.ReplaceAttachment(
				"report.md",
				new byte[] { 2 },
				n => attachments[n],
				n => attachments.Remove(n),
				(n, b) =>
				{
					if (failures-- > 0)
						throw new InvalidOperationException("Attachment too large.");
					attachments.Add(n, b);
				});

			replace.Should().Throw<InvalidOperationException>().WithMessage("Attachment too large.");
			attachments.Should().ContainKey("report.md").WhoseValue.Should().Equal(1);
		}

		private static DocumentBucket Bucket(string path)
		{
			return new DocumentBucket { StorageType = StorageType.Local, UploadPath = path, Extensions = string.Empty };
		}

		private DocumentBucket StoreBucket(string path)
		{
			var bucket = Bucket(path);
			bucket.Identifier = Guid.NewGuid().ToString();
			bucket.Name = "Replace " + bucket.Identifier;
			new DocumentHubApiHelper(this.connection).DocumentBuckets.Create(bucket);
			return bucket;
		}

		private string CreateStoredFile(string relativePath, string content)
		{
			var path = Path.Combine(this.publicRoot, relativePath);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, content);
			File.SetCreationTimeUtc(path, OriginalCreation);
			return path;
		}

		private string CreateSource(string name, string content)
		{
			var directory = Path.Combine(this.workspace, "source_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);
			var path = Path.Combine(directory, name);
			File.WriteAllText(path, content);
			File.SetLastWriteTimeUtc(path, SourceModification);
			return path;
		}
	}
}
