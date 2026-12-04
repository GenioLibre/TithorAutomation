using System.Globalization;
using System.Text;

namespace TithorAutomation.Servicios
{
    // Única regla para comparar nombres de moldes, capas y columnas del Excel.
    // Sin dependencias de CorelDRAW: se puede probar por separado.
    public static class TextoNormalizado
    {
        // Minúsculas, sin tildes y con un solo "_" entre palabras: "Talla Camiseta" -> "talla_camiseta".
        public static string Codigo(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;

            string normalizado =
                texto.Trim()
                     .ToLowerInvariant()
                     .Normalize(NormalizationForm.FormD);

            StringBuilder resultado = new StringBuilder();
            bool ultimoFueSeparador = false;

            foreach (char caracter in normalizado)
            {
                UnicodeCategory categoria = CharUnicodeInfo.GetUnicodeCategory(caracter);

                if (categoria == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsLetterOrDigit(caracter))
                {
                    resultado.Append(caracter);
                    ultimoFueSeparador = false;
                }
                else if (!ultimoFueSeparador && resultado.Length > 0)
                {
                    resultado.Append('_');
                    ultimoFueSeparador = true;
                }
            }

            return resultado.ToString().Trim('_');
        }
    }
}
