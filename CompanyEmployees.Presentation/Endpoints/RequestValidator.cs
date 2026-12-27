using System.ComponentModel.DataAnnotations;
using Shared.DataTransferObjects;

namespace CompanyEmployees.Presentation.Endpoints;

/// <summary>Data annotation validation, reported as { "Field": ["message"] }.</summary>
internal static class RequestValidator
{
	public static Dictionary<string, string[]> Validate(object model)
	{
		var errors = new Dictionary<string, string[]>();
		Collect(model, string.Empty, errors);

		var employees = model switch
		{
			CompanyForCreationDto company => company.Employees,
			CompanyForUpdateDto company => company.Employees,
			_ => null
		};

		foreach (var (index, employee) in (employees ?? []).Index())
			Collect(employee, $"Employees[{index}].", errors);

		return errors;
	}

	private static void Collect(object model, string prefix, Dictionary<string, string[]> errors)
	{
		var results = new List<ValidationResult>();
		Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

		foreach (var group in results.GroupBy(r => prefix + r.MemberNames.FirstOrDefault()))
			errors[group.Key] = [.. group.Select(r => r.ErrorMessage!)];
	}
}
