using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Service.Contracts;
using Shared.DataTransferObjects;

namespace CompanyEmployees.Presentation.Endpoints;

public static class EmployeeEndpoints
{
	public static IEndpointRouteBuilder MapEmployeeEndpoints(this IEndpointRouteBuilder app)
	{
		var group = app.MapGroup("/api/companies/{companyId:guid}/employees").RequireAuthorization();

		group.MapGet("/", GetEmployees);
		group.MapGet("/{id:guid}", GetEmployee).WithName("GetEmployeeForCompany");
		group.MapPost("/", CreateEmployee);
		group.MapPut("/{id:guid}", UpdateEmployee);
		group.MapPatch("/{id:guid}", PatchEmployee);
		group.MapDelete("/{id:guid}", DeleteEmployee);

		return app;
	}

	private static async Task<Negotiated<IEnumerable<EmployeeDto>>> GetEmployees(Guid companyId, IServiceManager service) =>
		new(await service.EmployeeService.GetEmployeesAsync(companyId, trackChanges: false));

	private static async Task<Negotiated<EmployeeDto>> GetEmployee(Guid companyId, Guid id, IServiceManager service) =>
		new(await service.EmployeeService.GetEmployeeAsync(companyId, id, trackChanges: false));

	private static async Task<IResult> CreateEmployee(Guid companyId, EmployeeForCreationDto? employee, IServiceManager service)
	{
		if (employee is null)
			return TypedResults.Text("EmployeeForCreationDto object is null", statusCode: StatusCodes.Status400BadRequest);

		if (RequestValidator.Validate(employee) is { Count: > 0 } errors)
			return TypedResults.UnprocessableEntity(errors);

		var created = await service.EmployeeService.CreateEmployeeForCompanyAsync(companyId, employee, trackChanges: false);

		return new Negotiated<EmployeeDto>(created,
			context => context.RequestServices.GetRequiredService<LinkGenerator>()
				.GetUriByName(context, "GetEmployeeForCompany", new { companyId, id = created.Id }));
	}

	private static async Task<IResult> UpdateEmployee(Guid companyId, Guid id, EmployeeForUpdateDto? employee,
		IServiceManager service)
	{
		if (employee is null)
			return TypedResults.Text("EmployeeForUpdateDto object is null", statusCode: StatusCodes.Status400BadRequest);

		if (RequestValidator.Validate(employee) is { Count: > 0 } errors)
			return TypedResults.UnprocessableEntity(errors);

		await service.EmployeeService.UpdateEmployeeForCompanyAsync(companyId, id, employee,
			compTrackChanges: false, empTrackChanges: true);

		return TypedResults.NoContent();
	}

	private static async Task<IResult> PatchEmployee(Guid companyId, Guid id,
		JsonPatchDocument<EmployeeForUpdateDto>? patchDoc, IServiceManager service)
	{
		if (patchDoc is null)
			return TypedResults.Text("patchDoc object sent from client is null.", statusCode: StatusCodes.Status400BadRequest);

		var (employeeToPatch, employeeEntity) = await service.EmployeeService.GetEmployeeForPatchAsync(companyId, id,
			compTrackChanges: false, empTrackChanges: true);

		var patchErrors = new List<string>();
		patchDoc.ApplyTo(employeeToPatch, error => patchErrors.Add(error.ErrorMessage));

		var errors = RequestValidator.Validate(employeeToPatch);
		if (patchErrors.Count > 0)
			errors[nameof(EmployeeForUpdateDto)] = [.. patchErrors];

		if (errors.Count > 0)
			return TypedResults.UnprocessableEntity(errors);

		await service.EmployeeService.SaveChangesForPatchAsync(employeeToPatch, employeeEntity);

		return TypedResults.NoContent();
	}

	private static async Task<NoContent> DeleteEmployee(Guid companyId, Guid id, IServiceManager service)
	{
		await service.EmployeeService.DeleteEmployeeForCompanyAsync(companyId, id, trackChanges: false);

		return TypedResults.NoContent();
	}
}
