using Entities.ErrorModel;
using Entities.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace CompanyEmployees.Extensions;

public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
	public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
	{
		context.Response.StatusCode = exception switch
		{
			NotFoundException => StatusCodes.Status404NotFound,
			BadRequestException => StatusCodes.Status400BadRequest,
			// Unreadable body, unsupported content type and similar client errors.
			BadHttpRequestException badRequest => badRequest.StatusCode,
			_ => StatusCodes.Status500InternalServerError
		};
		context.Response.ContentType = "application/json";

		if (context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
			LogUnhandled(exception);
		else
			LogRejected(context.Response.StatusCode, exception.Message);

		await context.Response.WriteAsync(new ErrorDetails
		{
			StatusCode = context.Response.StatusCode,
			Message = exception.Message
		}.ToString(), cancellationToken);

		return true;
	}

	[LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception")]
	private partial void LogUnhandled(Exception exception);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Request rejected with {StatusCode}: {Reason}")]
	private partial void LogRejected(int statusCode, string reason);
}
