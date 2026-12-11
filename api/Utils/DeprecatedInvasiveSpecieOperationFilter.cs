using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace api.Utils
{
    /// <summary>
    /// Marks the legacy InvasiveSpecie routes as deprecated in the OpenAPI
    /// document. They stay available for existing clients, but new
    /// integrations should use /api/v1/InvasiveSpecies.
    /// </summary>
    public class DeprecatedInvasiveSpecieOperationFilter : IOperationFilter
    {
        private const string DeprecatedRoute = "api/v1/InvasiveSpecie";

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            string? relativePath = context.ApiDescription.RelativePath;

            if (relativePath is null)
            {
                return;
            }

            if (relativePath.Equals(DeprecatedRoute, StringComparison.OrdinalIgnoreCase)
                || relativePath.StartsWith($"{DeprecatedRoute}/", StringComparison.OrdinalIgnoreCase))
            {
                operation.Deprecated = true;
            }
        }
    }
}
