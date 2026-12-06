using api.Models;
using api.Utils;
using Microsoft.EntityFrameworkCore;
using Swashbuckle.AspNetCore.Annotations;
using InvasiveSpecieEndpointMetadataMessages = api.Utils.Messages.EndpointMetadata.InvasiveSpecieEndpoint;
using Microsoft.AspNetCore.Mvc;
using static api.Utils.Functions;
using static api.Utils.Messages.EndpointMetadata;

namespace api.Routes
{
    public static class InvasiveSpecieRoutes
    {
        public static void RegisterInvasiveSpecieAPI(WebApplication app)
        {
            const string API_INVASIVE_SPECIE_ROUTE_COMPLETE = $"{Util.API_ROUTE}{Util.API_VERSION}{Util.INVASIVE_SPECIE_ROUTE}";
            const string API_INVASIVE_SPECIES_ROUTE_COMPLETE = $"{Util.API_ROUTE}{Util.API_VERSION}{Util.INVASIVE_SPECIES_ROUTE}";
            const string API_INVASIVE_SPECIE_TAG = "InvasiveSpecie";
            const string API_INVASIVE_SPECIES_TAG = "InvasiveSpecies";

            // Deprecated route, kept for backwards compatibility.
            RouteGroupBuilder deprecatedGroup = app.MapGroup(API_INVASIVE_SPECIE_ROUTE_COMPLETE).WithTags(API_INVASIVE_SPECIE_TAG);
            deprecatedGroup.CacheOutput();
            deprecatedGroup.AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers["Deprecation"] = "true";
                context.HttpContext.Response.Headers["Link"] = $"</{API_INVASIVE_SPECIES_ROUTE_COMPLETE}>; rel=\"successor-version\"";
                return await next(context);
            });

            // Canonical route with the correct spelling.
            RouteGroupBuilder group = app.MapGroup(API_INVASIVE_SPECIES_ROUTE_COMPLETE).WithTags(API_INVASIVE_SPECIES_TAG);
            group.CacheOutput();

            MapRoutes(deprecatedGroup);
            MapRoutes(group);
        }

        private static void MapRoutes(RouteGroupBuilder group)
        {
            group.MapGet(string.Empty, (DBContext db,
                [FromQuery, SwaggerParameter(Description = Swagger.sortedBy)] string? sortBy,
                [FromQuery, SwaggerParameter(Description = Swagger.sortDirection)] string? sortDirection) =>
            {
                var queryInvasiveSpecies = db.InvasiveSpecies.AsQueryable();
                (queryInvasiveSpecies, var isValidSort) = ApplySorting(queryInvasiveSpecies, sortBy, sortDirection);

                if (!isValidSort)
                {
                    return Results.BadRequest(RequestMessages.BadRequest);
                }

                var listInvasiveSpecies = queryInvasiveSpecies.ToList(); 
                return Results.Ok(listInvasiveSpecies); 
            })
            .Produces<List<InvasiveSpecie>?>(200)
            .WithMetadata(new SwaggerOperationAttribute(
                summary: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_LIST_SUMMARY,
                 description: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_LIST_DESCRIPTION
                 ));

            group.MapGet("/{id}", async (int id, DBContext db) =>
            {
                if (id <= 0)
                {
                    return Results.BadRequest();
                }

                var invasiveSpecie = await db.InvasiveSpecies.SingleOrDefaultAsync(p => p.Id == id);
                if (invasiveSpecie is null)
                {
                    return Results.NotFound();
                }

                return Results.Ok(invasiveSpecie);
            })
            .Produces<InvasiveSpecie?>(200)
            .WithMetadata(new SwaggerOperationAttribute(
                summary: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_BYID_SUMMARY,
                 description: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_BYID_DESCRIPTION
                 ));

            group.MapGet("/name/{name}", (string name, DBContext db) =>
            {
                var search = name.Trim().ToUpperInvariant();
                var invasiveSpecies = db.InvasiveSpecies
                    .Where(x => (x.Name ?? string.Empty).ToUpperInvariant().Contains(search))
                    .ToList();
                return Results.Ok(invasiveSpecies);
            })
            .Produces<List<InvasiveSpecie>?>(200)
            .WithMetadata(new SwaggerOperationAttribute(
                summary: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_BYNAME_SUMMARY,
                description: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_BYNAME_DESCRIPTION
                ));

            group.MapGet("/search/{keyword}", (string keyword, DBContext db) =>
            {
                string wellFormedKeyword = keyword.Trim().ToUpper().Normalize();
                var dbInvasiveSpecies = db.InvasiveSpecies.ToList();
                var invasiveSpecies = Functions.FilterObjectListPropertiesByKeyword<InvasiveSpecie>(dbInvasiveSpecies, wellFormedKeyword);
                return Results.Ok(invasiveSpecies);
            })
            .Produces<List<InvasiveSpecie>>(200)
            .WithMetadata(new SwaggerOperationAttribute(
                summary: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_SEARCH_SUMMARY,
                 description: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_SEARCH_DESCRIPTION
                 ));


            group.MapGet("/pagedList", async ([AsParameters] PaginationModel pagination, DBContext db) =>
            {
                if (pagination.Page <= 0 || pagination.PageSize <= 0)
                {
                    return Results.BadRequest();
                }

                var sortBy = pagination.SortBy ?? string.Empty;
                var sortDirectionStr = pagination.SortDirection?.ToString() ?? string.Empty;
                var queryInvasiveSpecies = db.InvasiveSpecies.AsQueryable();

                (queryInvasiveSpecies, var isValidSort) = ApplySorting(queryInvasiveSpecies, sortBy, sortDirectionStr);

                if (!isValidSort)
                {
                    return Results.BadRequest(RequestMessages.BadRequest);
                }

                var InvasiveSpecies = queryInvasiveSpecies.Skip((pagination.Page - 1) * pagination.PageSize).Take(pagination.PageSize);
                if (!await InvasiveSpecies.AnyAsync())
                {
                    return Results.NotFound();
                }

                var paginationResponse = new PaginationResponseModel<InvasiveSpecie>
                {
                    Page = pagination.Page,
                    PageSize = pagination.PageSize,
                    TotalRecords = await queryInvasiveSpecies.CountAsync(),
                    Data = await InvasiveSpecies.ToListAsync()
                };

                return Results.Ok(paginationResponse);
            })
            .Produces<PaginationResponseModel<InvasiveSpecie>>(200)
            .WithMetadata(new SwaggerOperationAttribute(
               summary: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_PAGEDLIST_SUMMARY,
                description: InvasiveSpecieEndpointMetadataMessages.MESSAGE_INVASIVE_SPECIE_PAGEDLIST_DESCRIPTION
                ));
        }
    }
}
