// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record GalleryItemRequest(string MediaRef, string AltText, string? Caption);
