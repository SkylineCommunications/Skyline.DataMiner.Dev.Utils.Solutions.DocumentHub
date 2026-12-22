namespace Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Linq;
	using Skyline.DataMiner.Net;
	using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient.Configurations;
	using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient.Exceptions;
	using Skyline.DataMiner.Solutions.DocumentHub.API.FileAdapters;
	using Skyline.DataMiner.Solutions.DocumentHub.API.Paging;
	using Skyline.DataMiner.Solutions.DocumentHub.API.StorageHandlers.DTOs;
	using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;

	/// <summary>
	/// Provides file related operations within DocumentHub.
	/// This class is the main entry point for uploading and reading files
	/// across different storage backends such as local storage and SharePoint.
	/// </summary>
	public class Files
	{
		/// <summary>
		/// The DataMiner connection used for communication with the system.
		/// </summary>
		private readonly IConnection _connection;

		private readonly FileValidator validator;

		private readonly Func<IConnection, DocumentBucket, IStorageHandler> _storageHandlerFactory;

		internal Files(IConnection connection)
			: this(connection, StorageHandlerFactory.Create)
		{
		}

		internal Files(IConnection connection, Func<string, string> scriptCredentials)
			: this(connection, (caller, bucket) => StorageHandlerFactory.Create(caller, bucket, scriptCredentials))
		{
		}

		internal Files(IConnection connection, Func<IConnection, DocumentBucket, IStorageHandler> storageHandlerFactory)
		{
			_connection = connection ?? throw new ArgumentNullException(nameof(connection));
			_storageHandlerFactory = storageHandlerFactory ?? throw new ArgumentNullException(nameof(storageHandlerFactory));
			validator = new FileValidator(_connection);
		}

		#region Download

		/// <summary>
		/// Downloads a DocumentHub file to a local destination using the storage configured by the bucket.
		/// </summary>
		/// <param name="bucket">The document bucket that contains the file.</param>
		/// <param name="file">A file returned by <see cref="ReadFiles(DocumentBucket,ReadFilesConfiguration)"/>.</param>
		/// <param name="destinationPath">The full local path, including file name, where the file will be saved.</param>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/>, <paramref name="file"/>, or <paramref name="destinationPath"/> is null or empty.
		/// </exception>
		/// <remarks>
		/// The download is first written to a temporary file in the destination directory. The destination
		/// is replaced only after the download succeeds, so failed downloads do not leave partial output.
		/// </remarks>
		public void DownloadFile(DocumentBucket bucket, IDocHubFile file, string destinationPath)
		{
			if (bucket == null)
			{
				throw new ArgumentNullException(nameof(bucket));
			}

			if (file == null)
			{
				throw new ArgumentNullException(nameof(file));
			}

			if (string.IsNullOrWhiteSpace(destinationPath))
			{
				throw new ArgumentNullException(nameof(destinationPath));
			}

			var storageHandler = _storageHandlerFactory(_connection, bucket);
			storageHandler.DownloadFile(file, destinationPath);
		}

		#endregion

		#region Upload

		/// <summary>
		/// Uploads a file to the storage location configured in the given document buckets.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and upload path.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file to upload.
		/// </param>
		/// <param name="name">
		/// Optional custom file name without extension.
		/// If null, the original file name is used.
		/// </param>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/> or <paramref name="filePath"/> is null.
		/// </exception>
		/// <exception cref="FileAlreadyExistsException">
		/// Thrown when a file with the same name and extension already exists in the target location.
		/// Use <see cref="ReplaceFile(DocumentBucket,string,string)"/> to replace it.
		/// </exception>
		/// <returns>
		/// The path or identifier of the uploaded file.
		/// </returns>
		public string UploadFile(DocumentBucket bucket, string filePath, string name = null)
		{
			var uploadData = validator.ValidateAndSanitizeFile(bucket, filePath, name);
			var validatedBucket = uploadData.Bucket;

			// Create appropriate storage handler based on bucket's storage type.
			var storageHandler = _storageHandlerFactory(_connection, validatedBucket);

			// Check for existing file to prevent overwriting.
			if (storageHandler.FileExists(new WebFileExistsData
			{
				Directory = bucket.UploadPath,
				Name = uploadData.Name,
			}))
			{
				throw AlreadyExists(uploadData.Name, $"The file '{uploadData.Name}' already exists.");
			}

			// Upload the file using the storage handler.
			return storageHandler.UploadFile(new WebFileUploadData(uploadData));
		}

		/// <summary>
		/// Uploads a file to the storage location configured in the given document bucket, linking it to a specific DOM instance.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and upload path.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file to upload.
		/// </param>
		/// <param name="domInstanceId">
		/// The unique identifier of the DOM instance to which the uploaded file should be linked.
		/// </param>
		/// <param name="name">
		/// Optional custom file name without extension.
		/// </param>
		/// <returns>
		/// The path or identifier of the uploaded file.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/>, <paramref name="filePath"/>, or <paramref name="domInstanceId"/> is null or empty.
		/// </exception>
		/// <exception cref="FileAlreadyExistsException">
		/// Thrown when a file with the same name and extension is already attached to the DOM instance.
		/// Use <see cref="ReplaceFile(DocumentBucket,string,Guid,string)"/> to replace it.
		/// </exception>
		public string UploadFile(DocumentBucket bucket, string filePath, Guid domInstanceId, string name = null)
		{
			// Validate parameters
			if (domInstanceId == Guid.Empty)
				throw new ArgumentNullException(nameof(domInstanceId));

			var uploadData = validator.ValidateAndSanitizeFile(bucket, filePath, name);
			var validatedBucket = uploadData.Bucket;

			// Create appropriate storage handler based on bucket's storage type.
			var storageHandler = _storageHandlerFactory(_connection, validatedBucket);

			// Check for existing file to prevent overwriting.
			if (storageHandler.FileExists(new DomFileExistsData
			{
				Bucket = validatedBucket,
				DomInstanceId = domInstanceId,
				Name = uploadData.Name,
			}))
			{
				throw AlreadyExists(uploadData.Name, $"The file '{uploadData.Name}' already exists in this DOM instance.");
			}

			// Upload the file using the storage handler.
			return storageHandler.UploadFile(new DomFileUploadData(uploadData)
			{
				DomInstanceId = domInstanceId,
			});
		}

		/// <summary>
		/// Uploads a file to the storage location configured in the given document bucket,
		/// allowing the caller to further qualify the bucket's UploadPath with an additional relative segment.
		/// Useful for adding a subfolder or logical qualifier without mutating the original bucket.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and base upload path.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file to upload.
		/// </param>
		/// <param name="uploadPathQualifier">
		/// Additional relative path segment to append to the bucket's UploadPath.
		/// May be null or empty to behave the same as <see cref="UploadFile(DocumentBucket,string,string)"/>.
		/// </param>
		/// <param name="name">
		/// Optional custom file name without extension.
		/// If null, the original file name is used.
		/// </param>
		/// <returns>
		/// The path or identifier of the uploaded file.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/> or <paramref name="filePath"/> is null.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown when called for DOM storage (use the DOM overload).
		/// </exception>
		/// <exception cref="FileAlreadyExistsException">
		/// Thrown when a file with the same name and extension already exists in the qualified location.
		/// </exception>
		public string UploadFile(DocumentBucket bucket, string filePath, string uploadPathQualifier, string name = null)
		{
			var uploadData = validator.ValidateAndSanitizeFile(bucket, filePath, name);

			// This overload is intended for web-like storage backends that use UploadPath.
			// DOM storage uses DOM instances instead; instruct caller to use the DOM overload.
			if (bucket.StorageType == StorageType.DOM)
				throw new InvalidOperationException("This overload is not supported for DOM storage. Use UploadFile(bucket, filePath, domInstanceId, name) instead.");

			var storageHandler = _storageHandlerFactory(_connection, bucket);

			// Build effective upload path (do not mutate original bucket).
			string basePath = bucket.UploadPath ?? string.Empty;
			basePath = basePath.TrimEnd('\\', '/');

			string qualifier = uploadPathQualifier ?? string.Empty;
			qualifier = qualifier.TrimStart('\\', '/');

			string effectiveUploadPath;
			if (string.IsNullOrEmpty(basePath))
				effectiveUploadPath = qualifier;
			else if (string.IsNullOrEmpty(qualifier))
				effectiveUploadPath = basePath;
			else
				effectiveUploadPath = basePath + "/" + qualifier; // use forward slash as logical separator for remote stores

			// Prevent overwriting existing file in the qualified path
			if (storageHandler.FileExists(new WebFileExistsData
			{
				Directory = effectiveUploadPath,
				Name = uploadData.Name,
			}))
			{
				throw AlreadyExists(uploadData.Name, $"The file '{uploadData.Name}' already exists.");
			}

			// Adjust the bucket's UploadPath so storage handlers see the qualified path
			uploadData.Bucket.UploadPath = effectiveUploadPath;

			// Upload using the adjusted bucket
			return storageHandler.UploadFile(new WebFileUploadData(uploadData));
		}

		#endregion

		#region Replace

		/// <summary>
		/// Replaces the content of an existing file in the storage location configured in the given document bucket.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and upload path. Use the DOM overload for DOM buckets.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file that holds the new content.
		/// </param>
		/// <param name="name">
		/// Optional name, without extension, of the stored file to replace.
		/// If null, the name of <paramref name="filePath"/> is used.
		/// </param>
		/// <returns>
		/// The path or identifier of the replaced file.
		/// </returns>
		/// <remarks>
		/// The stored file is resolved the same way as <see cref="UploadFile(DocumentBucket,string,string)"/> names a new
		/// file, so the extension always comes from <paramref name="filePath"/>. Like an overwrite in Windows, the stored
		/// file keeps its name, location, creation time and owner where the storage supports it; only its content and
		/// modification time change. SharePoint keeps the previous content as a version when library versioning is enabled.
		/// </remarks>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/> or <paramref name="filePath"/> is null.
		/// </exception>
		/// <exception cref="FileNotFoundException">
		/// Thrown when the source file or the stored file to replace does not exist.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown when called for DOM storage, or when the storage type does not support replacing files.
		/// </exception>
		public string ReplaceFile(DocumentBucket bucket, string filePath, string name = null)
		{
			var source = validator.ValidateAndSanitizeFile(bucket, filePath, name);
			if (source.Bucket.StorageType == StorageType.DOM)
				throw new InvalidOperationException("This overload is not supported for DOM storage. Use ReplaceFile(bucket, filePath, domInstanceId, name) instead.");

			return Replace(source.Bucket, new WebFileReplaceData
			{
				Bucket = source.Bucket,
				FilePath = source.FilePath,
				Name = source.Name,
				Directory = source.Bucket.UploadPath,
			});
		}

		/// <summary>
		/// Replaces the content of a file attached to a DOM instance of the given DOM bucket.
		/// </summary>
		/// <param name="bucket">
		/// The DOM document bucket.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file that holds the new content.
		/// </param>
		/// <param name="domInstanceId">
		/// The unique identifier of the DOM instance to which the file is attached.
		/// </param>
		/// <param name="name">
		/// Optional name, without extension, of the attachment to replace.
		/// If null, the name of <paramref name="filePath"/> is used.
		/// </param>
		/// <returns>
		/// The identifier of the DOM instance.
		/// </returns>
		/// <remarks>
		/// DOM attachments cannot be overwritten in place: the attachment is removed and added again, and the previous
		/// content is restored when adding the new content fails.
		/// </remarks>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/>, <paramref name="filePath"/>, or <paramref name="domInstanceId"/> is null or empty.
		/// </exception>
		/// <exception cref="FileNotFoundException">
		/// Thrown when the source file or the attachment to replace does not exist.
		/// </exception>
		public string ReplaceFile(DocumentBucket bucket, string filePath, Guid domInstanceId, string name = null)
		{
			if (domInstanceId == Guid.Empty)
				throw new ArgumentNullException(nameof(domInstanceId));

			var source = validator.ValidateAndSanitizeFile(bucket, filePath, name);
			return Replace(source.Bucket, new DomFileReplaceData
			{
				Bucket = source.Bucket,
				FilePath = source.FilePath,
				Name = source.Name,
				DomInstanceId = domInstanceId,
			});
		}

		/// <summary>
		/// Replaces the content of a file returned by <see cref="ReadFiles(DocumentBucket,ReadFilesConfiguration)"/>.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket that contains the file.
		/// </param>
		/// <param name="existingFile">
		/// The stored file to replace. Its name, location and DOM instance are kept.
		/// </param>
		/// <param name="filePath">
		/// The full local path of the file that holds the new content. It must have the same extension as <paramref name="existingFile"/>.
		/// </param>
		/// <returns>
		/// The path or identifier of the replaced file.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/>, <paramref name="existingFile"/> or <paramref name="filePath"/> is null.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// Thrown when <paramref name="filePath"/> has a different extension than <paramref name="existingFile"/>.
		/// </exception>
		/// <exception cref="FileNotFoundException">
		/// Thrown when the source file or the stored file to replace does not exist.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown when the storage type does not support replacing files.
		/// </exception>
		public string ReplaceFile(DocumentBucket bucket, IDocHubFile existingFile, string filePath)
		{
			if (existingFile == null)
				throw new ArgumentNullException(nameof(existingFile));

			var source = validator.ValidateAndSanitizeFile(bucket, filePath);
			var existingName = existingFile.GetFile();
			if (string.IsNullOrWhiteSpace(existingName))
				throw new ArgumentException("The file to replace has no name.", nameof(existingFile));

			// An unknown SharePoint folder would resolve to the library root and could replace a different file.
			if ((existingFile is DriveItemAdapter driveItem && !driveItem.HasKnownDirectory)
				|| (existingFile is SharePointFileInfo info && info.DirectoryKnown == false))
			{
				throw new ArgumentException(
					$"The folder of '{existingName}' is unknown. Read the file again without a search filter, or replace it by name.",
					nameof(existingFile));
			}

			if (!string.Equals(Path.GetExtension(source.FilePath), Path.GetExtension(existingName), StringComparison.OrdinalIgnoreCase))
			{
				throw new ArgumentException(
					$"'{Path.GetFileName(source.FilePath)}' cannot replace '{existingName}' because the file extensions differ.",
					nameof(filePath));
			}

			ReplaceData data = source.Bucket.StorageType == StorageType.DOM
				? (ReplaceData)new DomFileReplaceData { DomInstanceId = existingFile.GetInstanceId() }
				: new WebFileReplaceData { Directory = existingFile.GetDirectory() };
			data.Bucket = source.Bucket;
			data.FilePath = source.FilePath;
			data.Name = existingName;

			return Replace(source.Bucket, data);
		}

		#endregion

		#region Read

		/// <summary>
		/// Reads files associated with the specified document bucket.
		/// When <see cref="ReadFilesConfiguration.DomInstanceIds"/> is provided, only files linked
		/// to those DOM instances are returned and the bucket must be a valid DOM bucket.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and base path.
		/// </param>
		/// <param name="config">
		/// Optional configuration for paging, filtering, and DOM instance scoping.
		/// </param>
		/// <returns>
		/// A list of files represented as <see cref="IDocHubFile"/>.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="bucket"/> is null.
		/// </exception>
		/// <exception cref="ValidationException">
		/// Thrown if <see cref="ReadFilesConfiguration.DomInstanceIds"/> is set but the bucket
		/// is not a valid DOM bucket or the DOM source is missing.
		/// </exception>
		public List<IDocHubFile> ReadFiles(DocumentBucket bucket, ReadFilesConfiguration config = null)
		{
			config = config ?? new ReadFilesConfiguration();

			return config.DomInstanceIds != null
				? ReadDomFiles(bucket, config.DomInstanceIds, config.Context, config.Filter)
				: ReadFiles(bucket, config.Context, config.Filter);
		}

		/// <summary>
		/// Reads files associated with the specified document bucket.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and base path.
		/// </param>
		/// <param name="context">
		/// Optional paging context that maintains paging state between calls.
		/// Pass the same instance to continue paging.
		/// Use named arguments to skip this parameter if not needed.
		/// </param>
		/// <param name="filter">
		/// Optional case-insensitive filter applied to file names.
		/// Use named arguments to specify this parameter without passing a paging context.
		/// </param>
		/// <returns>
		/// A list of files represented as <see cref="IDocHubFile"/>.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="bucket"/> is null.
		/// </exception>
		/// <remarks>
		/// Named arguments allow callers to specify only the parameters they need:
		/// <code>
		/// ReadFiles(bucket, filter: "invoice");
		/// ReadFiles(bucket, context: pageData);
		/// </code>
		/// </remarks>
		private List<IDocHubFile> ReadFiles(DocumentBucket bucket, DocHubPageData context = null, string filter = null)
		{
			// Reusing the validation method for null check on bucket; filePath is irrelevant here so passing dummy value
			FileValidator.ValidateBaseParameters(bucket, "OK");

			ReadData data = bucket.StorageType == StorageType.DOM
				? (ReadData)new DomFileReadData()
				: new WebFileReadData();

			data.Bucket = bucket;
			data.Filter = filter;
			data.Context = context;

			return ReadFiles(bucket, data);
		}

		/// <summary>
		/// Reads files from a DOM source for the specified DOM instance IDs.
		/// </summary>
		/// <param name="bucket">
		/// The DOM bucket containing the <see cref="DomSource"/> module where the files are stored.
		/// </param>
		/// <param name="domInstanceIds">
		/// The DOM instance identifiers whose attachments should be retrieved.
		/// If this list is empty, all DOM instances in the specified module will be matched.
		/// If <c>null</c>, an <see cref="ArgumentNullException"/> is thrown.
		/// </param>
		/// <param name="context">
		/// Optional paging context that maintains paging state between calls.
		/// Pass the same instance to continue paging.
		/// Use named arguments to skip this parameter if not needed.
		/// </param>
		/// <param name="filter">
		/// Optional case-insensitive filter applied to file names.
		/// Use named arguments to specify this parameter without passing a paging context.
		/// </param>
		/// <returns>
		/// A list of files represented as <see cref="IDocHubFile"/>.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="domInstanceIds"/> is <c>null</c>.
		/// </exception>
		/// <exception cref="ValidationException">
		/// Thrown if the provided <paramref name="bucket"/> is not compatible with this method, or if the DOM source is missing.
		/// </exception>
		private List<IDocHubFile> ReadDomFiles(DocumentBucket bucket, IEnumerable<Guid> domInstanceIds, DocHubPageData context = null, string filter = null)
		{
			if (domInstanceIds == null)
				throw new ArgumentNullException(nameof(domInstanceIds));

			if (!validator.ValidateAndGetDOMSourceBucket(bucket, out DomSource domSource, out string errorMessage))
			{
				throw new ValidationException($"Invalid parameters for reading DOM files: {errorMessage}");
			}

			ReadData data = new DomFileReadData
			{
				Module = domSource.Module,
				DomInstanceIds = domInstanceIds.ToList(),
				Filter = filter,
				Context = context,
			};

			return ReadFiles(bucket, data);
		}

		/// <summary>
		/// Retrieves the raw bytes of a DOM attachment represented by the given <see cref="IDocHubDomFile"/> instance.
		/// </summary>
		/// <param name="domFile">
		/// The DOM file instance from which to retrieve the bytes.
		/// </param>
		/// <returns>
		/// A byte array containing the contents of the specified DOM attachment.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="domFile"/> is null.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown if the DOM instance referenced by <paramref name="domFile"/> cannot be found.
		/// </exception>
		public byte[] GetBytes(IDocHubDomFile domFile)
		{
			if (domFile == null)
				throw new ArgumentNullException(nameof(domFile));

			return GetBytes(domFile.GetModule(), domFile.GetInstanceId(), domFile.GetFile());
		}

		/// <summary>
		/// Retrieves the raw bytes of a DOM attachment from the specified module, instance, and filename.
		/// </summary>
		/// <param name="moduleId">
		/// The identifier of the DOM module containing the attachment.
		/// </param>
		/// <param name="instanceId">
		/// The unique identifier of the DOM instance containing the attachment.
		/// </param>
		/// <param name="filename">
		/// The name of the attachment file to retrieve.
		/// </param>
		/// <returns>
		/// A byte array containing the contents of the specified DOM attachment.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="moduleId"/> or <paramref name="filename"/> is null or empty.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown if the DOM instance identified by <paramref name="instanceId"/> cannot be found in the specified module.
		/// </exception>
		public byte[] GetBytes(string moduleId, Guid instanceId, string filename)
		{
			if (string.IsNullOrEmpty(moduleId))
				throw new ArgumentNullException(nameof(moduleId));
			if (string.IsNullOrEmpty(filename))
				throw new ArgumentNullException(nameof(filename));

			return new DomAttachmentsHandler(_connection).GetBytes(moduleId, instanceId, filename);
		}
		#endregion

		#region Search

		/// <summary>
		/// Executes a search query against the storage backend of the specified bucket and returns the matching files.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket defining the storage type and target library.
		/// Only buckets configured for <see cref="StorageType.SharePoint"/> support search today.
		/// </param>
		/// <param name="query">
		/// The search query. For SharePoint, this is a KQL query passed straight through to
		/// Microsoft Graph (e.g. <c>filetype:pdf title:"design doc"</c>).
		/// </param>
		/// <param name="config">
		/// Optional configuration for paging.
		/// </param>
		/// <returns>
		/// A list of files represented as <see cref="IDocHubFile"/>.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown if <paramref name="bucket"/> is null.
		/// </exception>
		/// <exception cref="ArgumentException">
		/// Thrown if <paramref name="query"/> is null, empty, or whitespace.
		/// </exception>
		/// <exception cref="NotSupportedException">
		/// Thrown if the bucket's storage type does not support search.
		/// </exception>
		public List<IDocHubFile> SearchFiles(DocumentBucket bucket, string query, SearchFilesConfiguration config = null)
		{
			if (bucket == null)
				throw new ArgumentNullException(nameof(bucket));
			if (string.IsNullOrWhiteSpace(query))
				throw new ArgumentException("A non-empty search query is required.", nameof(query));

			config = config ?? new SearchFilesConfiguration();

			var storageHandler = _storageHandlerFactory(_connection, bucket);

			if (!(storageHandler is ISearchableStorageHandler searchable))
				throw new NotSupportedException($"Search is not supported for storage type '{bucket.StorageType}'.");

			var data = new WebFileSearchData
			{
				Bucket = bucket,
				Query = query,
				Context = config.Context,
				Region = config.Region,
			};

			return searchable.SearchFiles(data);
		}

		#endregion

		#region Delete

		/// <summary>
		/// Deletes a document from local DataMiner storage.
		/// </summary>
		/// <param name="bucket">
		/// The document bucket that defines the upload path where the file is stored.
		/// Must use <see cref="StorageType.Local"/> storage.
		/// </param>
		/// <param name="fileName">
		/// The bucket-relative file path (including extension), or the full path of a listed local file.
		/// Full paths must remain inside the bucket's directory.
		/// </param>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="bucket"/> or <paramref name="fileName"/> is null.
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// Thrown when the bucket's storage type is not <see cref="StorageType.Local"/>.
		/// </exception>
		/// <exception cref="FileNotFoundException">
		/// Thrown when the file does not exist at the expected path.
		/// </exception>
		public void DeleteFile(DocumentBucket bucket, string fileName)
		{
			FileValidator.ValidateBaseParameters(bucket, fileName);

			var storageHandler = _storageHandlerFactory(_connection, bucket);

			if (!(storageHandler is IDeletableStorageHandler deletableHandler))
				throw new InvalidOperationException($"Delete is not supported for storage type '{bucket.StorageType}'.");

			var data = new DeleteData
			{
				Bucket = bucket,
				Name = fileName,
			};

			deletableHandler.DeleteFile(data);
		}

		#endregion

		#region Internal and Private Methods

		internal List<IDocHubFile> ReadFiles(DocumentBucket bucket, ReadData data)
		{
			var storageHandler = _storageHandlerFactory(_connection, bucket);
			return storageHandler.ReadFiles(data);
		}

		private static FileAlreadyExistsException AlreadyExists(string fileName, string message)
		{
			return new FileAlreadyExistsException(fileName, message + " Choose a different name or replace the existing file.", null);
		}

		private string Replace(DocumentBucket bucket, ReplaceData data)
		{
			var storageHandler = _storageHandlerFactory(_connection, bucket);
			if (!(storageHandler is IReplaceableStorageHandler replaceableHandler))
				throw new InvalidOperationException($"Replace is not supported for storage type '{bucket.StorageType}'.");

			// Checked here because a handler running behind the credential script boundary cannot surface the exception type.
			if (data is WebFileReplaceData web
				&& !storageHandler.FileExists(new WebFileExistsData { Directory = web.Directory, Name = web.Name }))
			{
				throw new FileNotFoundException($"The file '{web.Name}' was not found.", web.Name);
			}

			return replaceableHandler.ReplaceFile(data);
		}

		#endregion
	}
}