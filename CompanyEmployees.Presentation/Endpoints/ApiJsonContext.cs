using System.Text.Json.Serialization;
using Shared.DataTransferObjects;

namespace CompanyEmployees.Presentation.Endpoints;

/// <summary>Source-generated JSON metadata for the API payloads.</summary>
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CompanyDto))]
[JsonSerializable(typeof(IEnumerable<CompanyDto>))]
[JsonSerializable(typeof(EmployeeDto))]
[JsonSerializable(typeof(IEnumerable<EmployeeDto>))]
[JsonSerializable(typeof(CompanyForCreationDto))]
[JsonSerializable(typeof(IEnumerable<CompanyForCreationDto>))]
[JsonSerializable(typeof(CompanyForUpdateDto))]
[JsonSerializable(typeof(EmployeeForCreationDto))]
[JsonSerializable(typeof(EmployeeForUpdateDto))]
[JsonSerializable(typeof(Dictionary<string, string[]>))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
