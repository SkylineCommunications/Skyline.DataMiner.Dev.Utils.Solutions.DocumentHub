namespace Skyline.DataMiner.Solutions.DocumentHub.API.Security
{
	using System;

	/// <summary>Normalizes the stored SharePoint site URL, which is kept without scheme (for example <c>tenant.sharepoint.com/sites/Name</c>).</summary>
	internal static class SharePointSiteUrl
	{
		/// <summary>Removes the <c>https://</c> (or <c>http://</c>) scheme, surrounding whitespace and trailing slashes.</summary>
		/// <param name="siteUrl">The site URL as entered.</param>
		/// <returns>The site URL without scheme, or the input when it is null or blank.</returns>
		internal static string Normalize(string siteUrl)
		{
			if (string.IsNullOrWhiteSpace(siteUrl))
				return siteUrl;

			var value = siteUrl.Trim();
			foreach (var scheme in new[] { "https://", "http://" })
			{
				if (value.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
				{
					value = value.Substring(scheme.Length);
					break;
				}
			}

			return value.TrimEnd('/');
		}

		/// <summary>Returns the absolute HTTPS URL of the site.</summary>
		/// <param name="siteUrl">A stored site URL, with or without scheme.</param>
		/// <returns>The site URL prefixed with <c>https://</c>.</returns>
		internal static string ToHttps(string siteUrl)
		{
			return "https://" + Normalize(siteUrl);
		}
	}
}
