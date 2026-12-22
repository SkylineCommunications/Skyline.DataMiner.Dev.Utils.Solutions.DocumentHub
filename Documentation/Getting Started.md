# Getting Started

This documentation describes how to use the public API exposed by `Skyline.DataMiner.Solutions.DocumentHub`.

## Installation

Add the NuGet package to your solution:

```shell
dotnet add package Skyline.DataMiner.Dev.Utils.Solutions.DocumentHub
```

Depending on your project type, one of the following additional packages is also required:

- Automation scripts: `Skyline.DataMiner.Dev.Utils.Solutions.DocumentHub.Automation`
- Protocols: `Skyline.DataMiner.Dev.Utils.Solutions.DocumentHub.Protocol`
- GQI Ad-hoc Data Sources and custom operators: `Skyline.DataMiner.Dev.Utils.Solutions.DocumentHub.GQI`

> **Note**
> This library targets `.NET Framework 4.8`.

Use version **2.0.0** of the core and project-specific extension packages together.
The supported release minimum is DataMiner **10.6.11.0 - 17830**, enforced by the
Storage Installer. Native Automation credential retrieval first became available
in 10.6.10 / 10.7.0; the release deliberately requires the newer minimum.
Existing installations must follow
the [explicit credential migration](CredentialStorage.md) and rebuild consumers
for the Kiota-backed API before resuming operations.

## Entry Point

The `DocHubClient` class is the main entry point to the DocumentHub API.

It exposes:

- File operations for uploading and reading files across configured storage backends
- Support for multiple storage types (Local, SharePoint, DOM)
- Pagination for large file collections

The `IDocumentHubApiHelper` interface provides access to typed repositories for managing:

- Document Buckets
- DOM Sources
- SharePoint Configurations

### Obtaining an API Instance

To obtain an instance of the `DocHubClient` class, use the `GetDocHubClient` extension method. This extension method is available for automation scripts, connectors, GQI ad-hoc data sources, and custom operators.

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

// Automation scripts
var client = engine.GetDocHubClient();

// Protocols
var client = protocol.GetDocHubClient();

// GQI ad-hoc data sources and custom operators
var client = dms.GetDocHubClient();
```

On other places the instance can also be created starting from an `IConnection` object:

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

IConnection connection;
var client = new DocHubClient(connection);
```

To obtain an instance of the `IDocumentHubApiHelper`, use the `GetDocumentHubApiHelper` extension method:

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Helpers;

// Automation scripts
var helper = engine.GetDocumentHubApiHelper();

// Protocols
var helper = protocol.GetDocumentHubApiHelper();

// GQI ad-hoc data sources and custom operators
var helper = dms.GetDocumentHubApiHelper();
```

Or starting from an `IConnection` object:

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Extensions;

IConnection connection;
var helper = connection.GetDocumentHubApiHelper();
```

## Core Concepts

### Document Buckets

Document Buckets define how and where files are stored. Each bucket specifies a storage type, an upload path, allowed file extensions, and an optional size limit.

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Helpers;

var helper = engine.GetDocumentHubApiHelper();

// Read all document buckets
var buckets = helper.DocumentBuckets.ReadAll();

// Create a new document bucket
var bucket = helper.DocumentBuckets.Create(new DocumentBucket
{
    Name = "Reports",
    Description = "Monthly reports",
    UploadPath = "/reports",
    StorageType = StorageType.Local,
    Extensions = "pdf,docx,xlsx",
    SizeLimit = 10485760, // 10 MB
});
```

### Storage Types

The DocumentHub solution supports three storage backends:

- `StorageType.Local` – files stored on the DataMiner Agent's file system.
- `StorageType.SharePoint` – integration with SharePoint Online via Microsoft Graph. Multiple SharePoint configurations are supported, allowing buckets to connect to different sites or document libraries.
- `StorageType.DOM` – files attached directly to DOM instances.

#### Local storage paths

Local bucket upload paths are relative to `C:\Skyline DataMiner\Webpages\Public`.
An empty path or `/` selects the Public root and lists files recursively, including
`Icons` and `WebFileManager`. An upload path of `Icons` targets `Public\Icons`.
Existing extension and filename filters still apply. Web paths remain relative to
Webpages, e.g., `/Public/Icons/image.png`.

**Upgrade compatibility:** Earlier builds resolved relative paths under
`Public\WebFileManager`. Files are not moved and bucket configurations are not rewritten.
To keep a non-root bucket targeting its previous folder, explicitly prefix its upload
path with `WebFileManager` (e.g., `reports` becomes `WebFileManager/reports`).
To keep a bucket restricted to the old root, use `WebFileManager`; the default empty-path
bucket intentionally covers all of Public instead. Existing absolute paths inside Public
remain supported. Paths outside Public, alternate data streams, and filesystem reparse
points (including junctions and symbolic links) are rejected.

Uploads and existence checks use the same root as listing. Downloads validate the source
against Public; their caller-supplied destination is not a storage bucket path.
Deletion accepts a bucket-relative path or the full path returned by a listed local file
and verifies that it remains inside the bucket.

### SharePoint Configurations

SharePoint configurations hold non-secret Entra identifiers and site/library
metadata. Each immutable source owns a native Credentials Library client secret,
declared on the DocumentHub scripts that reach SharePoint. Source management requires native
credential/Automation permissions and the supported DataMiner 10.6.11.0 - 17830 minimum;
agent-local migration requires an unrestricted administrator.

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Helpers;
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

var helper = engine.GetDocumentHubApiHelper();

// sourceId is generated once by the caller and reused on every retry.
var marketingConfig = new SharePointConfiguration
{
    Identifier = sourceId,
    Name = "Marketing Site",
    TenantID = organizationId,
    ClientID = clientId,
    SiteURL = "contoso.sharepoint.com/sites/Marketing", // stored without https://; a scheme is removed on save
    DocumentLibraryName = "Shared Documents",
};
new SharePointSources(engine.GetUserConnection())
    .Save(marketingConfig, clientSecretFromNativePasswordControl);
```

The ID variables above are nonempty GUID strings supplied by the source form.
The secret variable is transient native-password input, never a script parameter,
DOM field or environment setting. Do not use the low-level repository `Create`
as a substitute: it persists metadata without provisioning credentials.
Separate sources may share tenant/client identifiers; their secrets remain isolated.

Each SharePoint document bucket references a specific configuration via its `SharePointConfiguration` property:

```csharp
var bucket = helper.DocumentBuckets.Create(new DocumentBucket
{
    Name = "Marketing Reports",
    StorageType = StorageType.SharePoint,
    UploadPath = "/reports",
    Extensions = "pdf,docx,xlsx",
    SharePointConfiguration = new SdmObjectReference<SharePointConfiguration>(marketingConfig),
});
```

#### Client Secret

The client secret is **not** part of SharePoint configuration or ordinary DOM
data. SLNet provisions a native `PasswordCredential`; only the DocumentHub
scripts that declare it retrieve it as a Token through
`engine.GetCredential(name).GetToken()`, where `name` is the credential's library
name. General SDK/GQI callers proxy non-secret operations to
`SLC-DH-AS-ManageSharePointSecret` instead of reading secret files.

```csharp
var client = engine.GetDocHubClient();

// These checks use the saved source's authorized native consumer.
bool hasSecret = client.Secrets.HasSharePointClientSecret(marketingConfig);
bool connected = client.Secrets.IsSharePointConnected(marketingConfig);

// An administrator can preserve the existing value on a metadata-only save.
new SharePointSources(engine.GetUserConnection()).Save(marketingConfig, null);
```

> **Note**
> Changing tenant/client requires a replacement secret. Pair-only save/has/delete
> overloads are obsolete and fail explicitly; a tenant/client pair is not unique.
> Removing an unlinked source through `SharePointSources.Delete(sourceId)` revokes
> only its managed binding and retains the native credential for other consumers.
> Follow [Credential storage](CredentialStorage.md) for the deterministic
> name/GUID convention, assignments, permissions and explicit legacy migration.

### DOM Sources

DOM Sources configure DOM-based storage by specifying the module where file attachments are stored.

For network shares, use Settings/native password controls or the authorized HTTP
source API. Username/password values belong in a native
`UserNameAndPasswordCredential`; source/module settings retain its GUID only.
Do not add password string fields to this model.

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Helpers;

var helper = engine.GetDocumentHubApiHelper();

var source = helper.DomSources.Create(new DomSource
{
    Name = "My DOM Source",
    Module = "my_dom_module",
});
```

### File Operations

The `DocHubClient.Files` property provides access to all file operations.
SharePoint calls require the native source consumer to be provisioned. Ordinary
users' local upload/download paths are restricted to DataMiner/DocumentHub
staging; the arbitrary local paths illustrated below require administrator access.
See the credential guide for the exact roots and live file-transfer prerequisites.

#### Uploading Files

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

var client = engine.GetDocHubClient();

// Upload a file to a document bucket
client.Files.UploadFile(bucket, @"C:\Documents\report.pdf");

// Upload with a custom file name
client.Files.UploadFile(bucket, @"C:\Documents\report.pdf", name: "monthly_report");

// Upload and link to a specific DOM instance
client.Files.UploadFile(bucket, @"C:\Documents\report.pdf", domInstanceId);

// Upload with a path qualifier (adds a subfolder — not supported for DOM storage)
client.Files.UploadFile(bucket, @"C:\Documents\report.pdf", "2024/January");
```

An upload never overwrites an existing file. When a file with the same name **and** extension already exists
(compared like Windows, ignoring case), `UploadFile` throws `FileAlreadyExistsException`. `report.md` and
`report.pdf` are different files.

#### Replacing Files

Use `ReplaceFile` to intentionally upload a new version of an existing file, for example a report whose content or
YAML lifecycle headers changed. Like an overwrite in Windows, the stored file keeps its name, location, creation time
and owner; only its content and modification time (`GetModifiedAt()`) change. SharePoint keeps the previous content
as a version when library versioning is enabled. Local and DOM storage do not keep previous versions.

```csharp
// Replace bucket/report.md (the extension always comes from the source file)
client.Files.ReplaceFile(bucket, @"C:\Documents\report.md");

// Replace bucket/report.md with a file that has another name
client.Files.ReplaceFile(bucket, @"C:\Documents\report-v2.md", name: "report");

// Replace an attachment of a DOM instance
client.Files.ReplaceFile(bucket, @"C:\Documents\report.md", domInstanceId);

// Replace an exact file returned by ReadFiles (keeps nested folders); the extensions must match
client.Files.ReplaceFile(bucket, existingFile, @"C:\Documents\report.md");
```

`ReplaceFile` throws `FileNotFoundException` when there is no file to replace.

#### Reading Files

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

var client = engine.GetDocHubClient();

// Read all files from a bucket
var files = client.Files.ReadFiles(bucket);

// Read files with a name filter
var files = client.Files.ReadFiles(bucket, new ReadFilesConfiguration { Filter = "report" });

// Read DOM files for specific DOM instances
var files = client.Files.ReadFiles(domBucket, new ReadFilesConfiguration
{
    DomInstanceIds = new[] { instanceId1, instanceId2 },
});

// Read with pagination
var config = new ReadFilesConfiguration { Context = pageContext };
var files = client.Files.ReadFiles(bucket, config);
```

#### Deleting Files

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

var client = engine.GetDocHubClient();

// Delete a file from a local storage bucket
client.Files.DeleteFile(bucket, "report.pdf");
```

> **Note**: Delete is only supported for `StorageType.Local` buckets.

#### Retrieving File Bytes

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;

var client = engine.GetDocHubClient();

// Get bytes from a DOM file
var domFiles = client.Files.ReadFiles(domBucket);
var domFile = domFiles.OfType<IDocHubDomFile>().First();
byte[] bytes = client.Files.GetBytes(domFile);

// Get bytes by module, instance ID, and filename
byte[] bytes = client.Files.GetBytes("my_module", instanceId, "report.pdf");
```

#### Searching Files

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient;
using Skyline.DataMiner.Solutions.DocumentHub.API.DocHubClient.Configurations;

var client = engine.GetDocHubClient();

// Basic KQL search against a SharePoint bucket
var results = client.Files.SearchFiles(spBucket, "filetype:pdf title:\"design doc\"");

// Search with pagination
var config = new SearchFilesConfiguration
{
    Context = new DocHubPageData { PageSize = 50 },
};
var page = client.Files.SearchFiles(spBucket, "quarterly report", config);
```

> **Note**: Search is only supported for `StorageType.SharePoint` buckets. The query is passed straight through to Microsoft Graph as a KQL query.

Search results resolve their file URLs through additional batched Graph metadata requests. This ensures that `GetWebPath()` and `GetFilePath()` return the actual file URL rather than a SharePoint item-details page, so image thumbnails and source links behave like unfiltered results. This also applies when `ReadFiles` receives a SharePoint KQL filter. If a metadata lookup fails, the error is propagated and the pending page is retained in the paging context for retry.

## Basic Usage

Once you have instances of the `DocHubClient` and `IDocumentHubApiHelper`, you can start using their features.

### Creating Objects

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;

// Create a document bucket for local storage
var localBucket = helper.DocumentBuckets.Create(new DocumentBucket
{
    Name = "Local Reports",
    StorageType = StorageType.Local,
    UploadPath = "/reports/local",
    Extensions = "pdf,docx",
});

// Create a document bucket for SharePoint storage
var spBucket = helper.DocumentBuckets.Create(new DocumentBucket
{
    Name = "SharePoint Documents",
    StorageType = StorageType.SharePoint,
    UploadPath = "/shared",
    Extensions = "pdf,docx,xlsx,pptx",
});

// Upload a file to the local bucket
client.Files.UploadFile(localBucket, @"C:\Reports\Q1.pdf");
```

### Reading Objects

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;

// Read all document buckets
var buckets = helper.DocumentBuckets.ReadAll();

// Read all SharePoint configurations
var configs = helper.SharePointConfigurations.ReadAll();

// Read all DOM sources
var sources = helper.DomSources.ReadAll();

// Read files from a specific bucket
var files = client.Files.ReadFiles(buckets.First());
```

### Updating Objects

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;

// Update a document bucket
bucket.Name = "Updated Reports";
bucket.Extensions = "pdf,docx,xlsx,csv";
helper.DocumentBuckets.Update(bucket);
```

### Deleting Objects

```csharp
using Skyline.DataMiner.Solutions.DocumentHub.SDM.Models;

// Delete a document bucket
helper.DocumentBuckets.Delete(bucket);

// Delete a file from a local storage bucket
client.Files.DeleteFile(bucket, "old_report.pdf");
```

## Next Steps

- [Quick Reference](Quick%20Reference.md) – Common snippets for file operations, repositories, and filtering
