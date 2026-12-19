// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Diagnostics.Core.Modules.Network;

public sealed record HttpsResponse(
    int StatusCode,
    string? ContentType,
    long BodyBytesRead,
    bool BodyTruncated);

public interface IHttpsClient
{
    Task<Result<HttpsResponse>> GetAsync(Uri url, CancellationToken cancellationToken);
}
