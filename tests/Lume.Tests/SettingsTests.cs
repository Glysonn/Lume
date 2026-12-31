using Lume.Core.Projects;

namespace Lume.Tests;

public class SettingsTests
{
    [Fact]
    public void TemaEscolhidoFicaGuardadoEntreAberturas()
    {
        var folder = Directory.CreateTempSubdirectory("lume-tema-").FullName;
        try
        {
            var store = new ProjectStore(folder);
            var settings = store.LoadSettings();
            Assert.Null(settings.DarkTheme); // sem escolha, segue o sistema
            settings.DarkTheme = false;
            store.SaveSettings(settings);
            Assert.False(new ProjectStore(folder).LoadSettings().DarkTheme);
        }
        finally { Directory.Delete(folder, true); }
    }
}
