using Entities.Exceptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Service.Contracts;
using Shared.DataTransferObjects;

namespace CompanyEmployees.Presentation.Endpoints;

public static class CompanyEndpoints
{
	public static IEndpointRouteBuilder MapCompanyEndpoints(this IEndpointRouteBuilder app)
	{
		var group = app.MapGroup("/api/companies").RequireAuthorization();

		group.MapGet("/", GetCompanies).RequireAuthorization(policy => policy.RequireRole("Administrator"));
		group.MapGet("/{id:guid}", GetCompany).WithName("CompanyById");
		group.MapGet("/collection/({ids})", GetCompanyCollection);
		group.MapPost("/", CreateCompany);
		group.MapPost("/collection", CreateCompanyCollection);
		group.MapPut("/{id:guid}", UpdateCompany);
		group.MapDelete("/{id:guid}", DeleteCompany);

		return app;
	}

	private static async Task<Negotiated<IEnumerable<CompanyDto>>> GetCompanies(IServiceManager service) =>
		new(await service.CompanyService.GetAllCompaniesAsync(trackChanges: false));

	private static async Task<Negotiated<CompanyDto>> GetCompany(Guid id, IServiceManager service) =>
		new(await service.CompanyService.GetCompanyAsync(id, trackChanges: false));

	private static async Task<Negotiated<IEnumerable<CompanyDto>>> GetCompanyCollection(string ids, IServiceManager service)
	{
		var parsed = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(value => Guid.TryParse(value, out var id) ? id : throw new IdParametersBadRequestException())
			.ToArray();

		return new(await service.CompanyService.GetByIdsAsync(parsed, trackChanges: false));
	}

	private static async Task<IResult> CreateCompany(CompanyForCreationDto? company, IServiceManager service)
	{
		if (company is null)
			return TypedResults.Text("CompanyForCreationDto object is null", statusCode: StatusCodes.Status400BadRequest);

		if (RequestValidator.Validate(company) is { Count: > 0 } errors)
			return TypedResults.UnprocessableEntity(errors);

		var created = await service.CompanyService.CreateCompanyAsync(company);

		return new Negotiated<CompanyDto>(created,
			context => context.RequestServices.GetRequiredService<LinkGenerator>()
				.GetUriByName(context, "CompanyById", new { id = created.Id }));
	}

	private static async Task<IResult> CreateCompanyCollection(
		// Without [FromBody], minimal APIs resolve any IEnumerable<T> from the service container.
		[FromBody] IEnumerable<CompanyForCreationDto>? companyCollection, IServiceManager service)
	{
		foreach (var company in companyCollection ?? [])
		{
			if (RequestValidator.Validate(company) is { Count: > 0 } errors)
				return TypedResults.UnprocessableEntity(errors);
		}

		// The service rejects a null collection.
		var (companies, ids) = await service.CompanyService.CreateCompanyCollectionAsync(companyCollection!);

		// LinkGenerator cannot build URLs for the "({ids})" segment, so this one is composed by hand.
		return new Negotiated<IEnumerable<CompanyDto>>(companies, context => UriHelper.BuildAbsolute(
			context.Request.Scheme, context.Request.Host, context.Request.PathBase,
			$"/api/companies/collection/({ids})"));
	}

	private static async Task<IResult> UpdateCompany(Guid id, CompanyForUpdateDto? company, IServiceManager service)
	{
		if (company is null)
			return TypedResults.Text("CompanyForUpdateDto object is null", statusCode: StatusCodes.Status400BadRequest);

		if (RequestValidator.Validate(company) is { Count: > 0 } errors)
			return TypedResults.UnprocessableEntity(errors);

		await service.CompanyService.UpdateCompanyAsync(id, company, trackChanges: true);

		return TypedResults.NoContent();
	}

	private static async Task<NoContent> DeleteCompany(Guid id, IServiceManager service)
	{
		await service.CompanyService.DeleteCompanyAsync(id, trackChanges: false);

		return TypedResults.NoContent();
	}
}
