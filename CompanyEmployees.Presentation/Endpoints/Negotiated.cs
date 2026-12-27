using System.Collections.Concurrent;
using System.Runtime.Serialization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using Shared.DataTransferObjects;

namespace CompanyEmployees.Presentation.Endpoints;

/// <summary>
/// Writes a value as JSON, XML or (companies only) CSV, depending on the Accept header.
/// Answers 406 when none of the accepted media types is supported.
/// </summary>
/// <param name="value">The body to write.</param>
/// <param name="createdAt">When given, the answer is 201 with this as the Location header.</param>
internal sealed class Negotiated<T>(T value, Func<HttpContext, string?>? createdAt = null) : IResult
{
	private static readonly ConcurrentDictionary<Type, DataContractSerializer> XmlSerializers = new();

	public async Task ExecuteAsync(HttpContext context)
	{
		var mediaType = SelectMediaType(context.Request);
		var response = context.Response;
		if (mediaType is null)
		{
			response.StatusCode = StatusCodes.Status406NotAcceptable;
			return;
		}

		if (createdAt is not null)
		{
			response.StatusCode = StatusCodes.Status201Created;
			response.Headers.Location = createdAt(context);
		}

		var contentType = mediaType + "; charset=utf-8";
		if (mediaType.EndsWith("json"))
		{
			await response.WriteAsJsonAsync(value, options: null, contentType, context.RequestAborted);
			return;
		}

		response.ContentType = contentType;
		if (mediaType.EndsWith("xml"))
		{
			using var buffer = new MemoryStream();
			XmlSerializers.GetOrAdd(value!.GetType(), type => new DataContractSerializer(type))
				.WriteObject(buffer, value);
			await response.Body.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), context.RequestAborted);
			return;
		}

		await response.WriteAsync(ToCsv(), context.RequestAborted);
	}

	private static string? SelectMediaType(HttpRequest request)
	{
		var accept = request.GetTypedHeaders().Accept;
		if (accept.Count == 0)
			return "application/json";

		var supportsCsv = typeof(IEnumerable<CompanyDto>).IsAssignableFrom(typeof(T)) || typeof(T) == typeof(CompanyDto);

		foreach (var candidate in accept.OrderByDescending(a => a.Quality ?? 1))
		{
			if (candidate.Quality == 0)
				continue;

			foreach (var supported in (ReadOnlySpan<string>)
				["application/json", "text/json", "application/xml", "text/xml", "text/csv"])
			{
				if ((supportsCsv || supported != "text/csv") &&
					new MediaTypeHeaderValue(supported).IsSubsetOf(candidate))
					return supported;
			}
		}

		return null;
	}

	private string ToCsv()
	{
		var buffer = new StringBuilder();
		foreach (var company in value as IEnumerable<CompanyDto> ?? [(CompanyDto)(object)value!])
			buffer.AppendLine($"{company.Id},\"{company.Name}\",\"{company.FullAddress}\"");

		return buffer.ToString();
	}
}
