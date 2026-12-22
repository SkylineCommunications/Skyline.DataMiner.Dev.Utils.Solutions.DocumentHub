namespace Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient.Exceptions
{
	using System;
	using System.Runtime.Serialization;

	/// <summary>
	/// The exception that is thrown when an upload targets a file name that already exists in the target location.
	/// </summary>
	/// <remarks>
	/// File names are compared like Windows does: the name and the extension must both match, ignoring case.
	/// Use <c>Files.ReplaceFile</c> to intentionally replace the existing file.
	/// </remarks>
	[Serializable]
	public class FileAlreadyExistsException : InvalidOperationException
	{
		/// <summary>Initializes a new instance of the <see cref="FileAlreadyExistsException"/> class.</summary>
		public FileAlreadyExistsException()
		{
		}

		/// <summary>Initializes a new instance of the <see cref="FileAlreadyExistsException"/> class.</summary>
		/// <param name="message">The message that describes the error.</param>
		public FileAlreadyExistsException(string message) : base(message)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="FileAlreadyExistsException"/> class.</summary>
		/// <param name="message">The message that describes the error.</param>
		/// <param name="innerException">The exception that caused this exception.</param>
		public FileAlreadyExistsException(string message, Exception innerException) : base(message, innerException)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="FileAlreadyExistsException"/> class.</summary>
		/// <param name="fileName">The name, including extension, of the existing file.</param>
		/// <param name="message">The message that describes the error.</param>
		/// <param name="innerException">The exception that caused this exception, or <see langword="null"/>.</param>
		public FileAlreadyExistsException(string fileName, string message, Exception innerException) : base(message, innerException)
		{
			FileName = fileName;
		}

		/// <summary>Initializes a new instance of the <see cref="FileAlreadyExistsException"/> class with serialized data.</summary>
		/// <param name="info">The serialized object data.</param>
		/// <param name="context">The contextual information about the source or destination.</param>
		protected FileAlreadyExistsException(SerializationInfo info, StreamingContext context) : base(info, context)
		{
			FileName = info.GetString(nameof(FileName));
		}

		/// <summary>Gets the name, including extension, of the existing file.</summary>
		public string FileName { get; }

		/// <inheritdoc/>
		public override void GetObjectData(SerializationInfo info, StreamingContext context)
		{
			base.GetObjectData(info, context);
			info.AddValue(nameof(FileName), FileName);
		}
	}
}
