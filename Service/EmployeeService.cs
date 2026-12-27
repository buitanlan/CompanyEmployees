using Contracts;
using Entities.Exceptions;
using Entities.Models;
using Service.Contracts;
using Shared.DataTransferObjects;

namespace Service;

internal sealed class EmployeeService : IEmployeeService
{
	private readonly IRepositoryManager _repository;

	public EmployeeService(IRepositoryManager repository)
	{
		_repository = repository;
	}

	public async Task<IEnumerable<EmployeeDto>> GetEmployeesAsync(Guid companyId, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeesFromDb = await _repository.Employee.GetEmployeesAsync(companyId, trackChanges);
		var employeesDto = employeesFromDb.ToDtos();

		return employeesDto;
	}

	public async Task<EmployeeDto> GetEmployeeAsync(Guid companyId, Guid id, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeeDb = await _repository.Employee.GetEmployeeAsync(companyId, id, trackChanges);
		if (employeeDb is null)
			throw new EmployeeNotFoundException(id);

		var employee = employeeDb.ToDto();
		return employee;
	}

	public async Task<EmployeeDto> CreateEmployeeForCompanyAsync(Guid companyId,
		EmployeeForCreationDto employeeForCreation, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeeEntity = employeeForCreation.ToEntity();

		_repository.Employee.CreateEmployeeForCompany(companyId, employeeEntity);
		await _repository.SaveAsync();

		var employeeToReturn = employeeEntity.ToDto();

		return employeeToReturn;
	}

	public async Task DeleteEmployeeForCompanyAsync(Guid companyId, Guid id, bool trackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, trackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeeForCompany = await _repository.Employee.GetEmployeeAsync(companyId, id, trackChanges);
		if (employeeForCompany is null)
			throw new EmployeeNotFoundException(id);

		_repository.Employee.DeleteEmployee(employeeForCompany);
		await _repository.SaveAsync();
	}

	public async Task UpdateEmployeeForCompanyAsync(Guid companyId, Guid id,
		EmployeeForUpdateDto employeeForUpdate,
		bool compTrackChanges, bool empTrackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, compTrackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeeEntity = await _repository.Employee.GetEmployeeAsync(companyId, id, empTrackChanges);
		if (employeeEntity is null)
			throw new EmployeeNotFoundException(id);

		employeeForUpdate.ApplyTo(employeeEntity);
		await _repository.SaveAsync();
	}

	public async Task<(EmployeeForUpdateDto employeeToPatch, Employee employeeEntity)> GetEmployeeForPatchAsync
		(Guid companyId, Guid id, bool compTrackChanges, bool empTrackChanges)
	{
		var company = await _repository.Company.GetCompanyAsync(companyId, compTrackChanges);
		if (company is null)
			throw new CompanyNotFoundException(companyId);

		var employeeEntity = await _repository.Employee.GetEmployeeAsync(companyId, id, empTrackChanges);
		if (employeeEntity is null)
			throw new EmployeeNotFoundException(companyId);

		var employeeToPatch = employeeEntity.ToUpdateDto();

		return (employeeToPatch, employeeEntity);
	}

	public async Task SaveChangesForPatchAsync(EmployeeForUpdateDto employeeToPatch, Employee employeeEntity)
	{
		employeeToPatch.ApplyTo(employeeEntity);
		await _repository.SaveAsync();
	}
}
