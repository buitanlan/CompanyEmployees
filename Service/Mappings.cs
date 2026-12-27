using Entities.Models;
using Shared.DataTransferObjects;

namespace Service;

/// <summary>Hand-written mapping: no reflection, and the compiler checks it.</summary>
internal static class Mappings
{
	public static CompanyDto ToDto(this Company company) => new()
	{
		Id = company.Id,
		Name = company.Name,
		FullAddress = company.Address + ' ' + company.Country
	};

	public static CompanyDto[] ToDtos(this IEnumerable<Company> companies) =>
		[.. companies.Select(ToDto)];

	public static EmployeeDto ToDto(this Employee employee) => new()
	{
		Id = employee.Id,
		Name = employee.Name!,
		Age = employee.Age,
		Position = employee.Position!
	};

	public static EmployeeDto[] ToDtos(this IEnumerable<Employee> employees) =>
		[.. employees.Select(ToDto)];

	public static Company ToEntity(this CompanyForCreationDto dto) => new()
	{
		Name = dto.Name,
		Address = dto.Address,
		Country = dto.Country,
		Employees = dto.Employees?.Select(ToEntity).ToList() ?? []
	};

	public static Employee ToEntity(this EmployeeForManipulationDto dto) => new()
	{
		Name = dto.Name,
		Age = dto.Age,
		Position = dto.Position
	};

	public static void ApplyTo(this CompanyForUpdateDto dto, Company company)
	{
		company.Name = dto.Name;
		company.Address = dto.Address;
		company.Country = dto.Country;
		// Employees sent with an update are added to the company.
		if (dto.Employees is not null)
			company.Employees = dto.Employees.Select(ToEntity).ToList();
	}

	public static void ApplyTo(this EmployeeForUpdateDto dto, Employee employee)
	{
		employee.Name = dto.Name;
		employee.Age = dto.Age;
		employee.Position = dto.Position;
	}

	public static EmployeeForUpdateDto ToUpdateDto(this Employee employee) => new()
	{
		Name = employee.Name,
		Age = employee.Age,
		Position = employee.Position
	};
}
