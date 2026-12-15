// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Student;

// The addresses the keys of «Викладачі» lead to; the path words are the public site's own, not copy a person reads.
internal static class MyTeachersRoutes
{
    public const string Seek = "/шукаю";

    public static string Class(Guid slotId) => $"/me/event/{slotId}";

    public const string Bring = "/bring-flowos";

    public static string SeekTeacher(string slug) => $"/p/{slug}/шукаю";
}
