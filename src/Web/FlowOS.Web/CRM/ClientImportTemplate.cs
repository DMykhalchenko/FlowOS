// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.Web.CRM;

// Google v2 G1 (#10255) — «Завантажити шаблон .csv» of the student import: the header names the reader recognises, and one example row. A BOM leads the file so Excel opens the Cyrillic as UTF-8.
public static class ClientImportTemplate
{
    public const string FileName = "students-template.csv";

    private const string Content = "Імʼя,Прізвище,Телефон,Email\r\nІрина,Мороз,067 123 45 67,ira@example.com\r\n";

    public static string Href()
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(Content)).ToArray();
        return "data:text/csv;charset=utf-8;base64," + Convert.ToBase64String(bytes);
    }
}
