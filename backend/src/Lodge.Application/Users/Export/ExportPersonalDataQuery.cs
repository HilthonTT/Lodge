using Lodge.Application.Abstractions.Messaging;
using Lodge.Contracts.Users.Export;

namespace Lodge.Application.Users.Export;

/// <summary>
/// Collects everything Lodge stores about the current user, for download as a JSON file.
/// </summary>
public sealed record ExportPersonalDataQuery : IQuery<DataExportResponse>;
