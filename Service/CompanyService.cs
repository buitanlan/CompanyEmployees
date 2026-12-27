using Contracts;
using Entities.Exceptions;
using Entities.Models;
using Service.Contracts;
using Shared.DataTransferObjects;

namespace Service;

internal sealed class CompanyService : ICompanyService
{
	private readonly IRepositoryManager _repository;

	public CompanyService(IRepositoryManager repository)
	{
		_repository = repository;
	}

	public async Task<IEnumerable<CompanyDto>> GetAllCompaniesAsync(bool trackChanges)
	{
		var companies = await _repository.Company.GetAllCompaniesAsync(trackChanges);

		var companiesDto = companies.ToDtos();

		return companiesDto;
	}

	public async Task<CompanyDto> GetCompanyAsync(Guid id, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(id, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(id);

		var companyDto = company.ToDto();
		return companyDto;
	}

	public async Task<CompanyDto> CreateCompanyAsync(CompanyForCreationDto company)
	{
		var companyEntity = company.ToEntity();

		_repository.Company.CreateCompany(companyEntity);
		await _repository.SaveAsync();

		var companyToReturn = companyEntity.ToDto();

		return companyToReturn;
	}

	public async Task<IEnumerable<CompanyDto>> GetByIdsAsync(IEnumerable<Guid> ids, bool trackChanges)
	{
		if (ids is null)
			throw new IdParametersBadRequestException();

		var companyEntities = await _repository.Company.GetByIdsAsync(ids, trackChanges);
		if (ids.Count() != companyEntities.Count())
			throw new CollectionByIdsBadRequestException();

		var companiesToReturn = companyEntities.ToDtos();

		return companiesToReturn;
	}

	public async Task<(IEnumerable<CompanyDto> companies, string ids)> CreateCompanyCollectionAsync
		(IEnumerable<CompanyForCreationDto> companyCollection)
	{
		if (companyCollection is null)
			throw new CompanyCollectionBadRequest();

		var companyEntities = companyCollection.Select(c => c.ToEntity()).ToList();
		foreach (var company in companyEntities)
		{
			_repository.Company.CreateCompany(company);
		}

		await _repository.SaveAsync();

		var companyCollectionToReturn = companyEntities.ToDtos();
		var ids = string.Join(",", companyCollectionToReturn.Select(c => c.Id));

		return (companies: companyCollectionToReturn, ids: ids);
	}

	public async Task DeleteCompanyAsync(Guid companyId, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		_repository.Company.DeleteCompany(company);
		await _repository.SaveAsync();
	}

	public async Task UpdateCompanyAsync(Guid companyId,
		CompanyForUpdateDto companyForUpdate, bool trackChanges)
	{
		var companyEntity = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (companyEntity is null)
			throw new CompanyNotFoundException(companyId);

		companyForUpdate.ApplyTo(companyEntity);
		await _repository.SaveAsync();
	}
}
