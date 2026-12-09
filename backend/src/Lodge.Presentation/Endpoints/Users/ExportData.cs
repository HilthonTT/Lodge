using System.Globalization;
using System.Text.Json;
using Lodge.Application.Users.Export;
using Lodge.Contracts.Users.Export;
using Lodge.Domain.Core.Primitives;
using Lodge.Presentation.Extensions;
using Lodge.Presentation.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Lodge.Presentation.Endpoints.Users;

/// <summary>
/// Downloads everything Lodge stores about the current user as a JSON file (<c>lodge-data-yyyy-MM-dd.json</c>).
/// </summary>
internal sealed class ExportData : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("users/me/export", async (
            ISender sender,
            IOptions<JsonOptions> jsonOptions,
            CancellationToken cancellationToken) =>
        {
            Result<DataExportResponse> result = await sender.Send(new ExportPersonalDataQuery(), cancellationToken);

            return result.Match(
                export => Results.File(
                    JsonSerializer.SerializeToUtf8Bytes(export, jsonOptions.Value.SerializerOptions),
                    "application/json",
                    $"lodge-data-{export.ExportedOnUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json"),
                CustomResults.Problem);
        })
        .WithTags(Tags.Users)
        .RequireAuthorization()
        .Produces<DataExportResponse>(StatusCodes.Status200OK, "application/json");
    }
}
