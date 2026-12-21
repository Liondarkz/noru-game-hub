using Noru.Core.Domain;
using Noru.Streaming.Network;

namespace Noru.Streaming.Tv;

public enum TvSystem { Unknown = 0, LgWebOs = 1, AndroidTv = 2, SamsungTizen = 3, Other = 4 }

public enum TvConnection { Unknown = 0, Ethernet100 = 1, Ethernet1000 = 2, WiFi = 3 }

public enum FindingLevel { Ok = 0, Info = 1, Warning = 2, Problem = 3 }

/// <summary>A diagnosis line. <see cref="Source"/> says where the value comes from: "real" (measured now on this PC),
/// "derivado" (calculated from real values or from what you told NORU) or "documentação" (the client project's docs).</summary>
public sealed record Finding(FindingLevel Level, string Text, string Source);

public sealed record TvAdvice(CompatibilityStatus Status, string Client, string Summary, IReadOnlyList<string> Steps, string? Link);

public static class TvGuide
{
    public const string MoonlightTvUrl = "https://github.com/mariotaku/moonlight-tv";
    public const string MoonlightUrl = "https://moonlight-stream.org";

    public static string Label(TvSystem system) => system switch
    {
        TvSystem.LgWebOs => "LG (webOS)",
        TvSystem.AndroidTv => "Android TV / Google TV",
        TvSystem.SamsungTizen => "Samsung (Tizen)",
        TvSystem.Other => "Outra (Roku, Vidaa, etc.)",
        _ => "Não sei",
    };

    public static TvAdvice Advice(TvSystem system) => system switch
    {
        TvSystem.LgWebOs => new TvAdvice(CompatibilityStatus.NeedsVerification, "Moonlight TV (comunitário)",
            "Funciona em TVs LG com webOS, mas não está na LG Content Store: a instalação é manual, pelo Modo Desenvolvedor da LG. " +
            "Segundo o projeto, TVs com webOS 5 ou mais novo (2020 em diante, como a sua de 2022) decodificam HEVC e o recomendado é 35–40 Mbps. Ainda não testado pelo NORU na sua TV.",
            [
                "Na TV: crie/entre numa conta LG Developer e instale o app \"Developer Mode\" da LG Content Store; ative o modo desenvolvedor (a TV reinicia).",
                "No PC: instale o webOS Dev Manager (projeto webosbrew) e adicione a TV pelo IP e pela senha mostrada no app Developer Mode.",
                "Baixe o arquivo .ipk do Moonlight TV na página de versões do projeto e instale pela aba de apps do Dev Manager.",
                "A sessão do Modo Desenvolvedor expira: renove-a no app Developer Mode quando ele avisar, senão o Moonlight TV some da TV.",
                "Abra o Moonlight TV: ele deve encontrar este PC sozinho. Escolha-o e digite no NORU o PIN que aparecer na TV.",
            ],
            MoonlightTvUrl),
        TvSystem.AndroidTv => new TvAdvice(CompatibilityStatus.Compatible, "Moonlight (oficial)",
            "O Moonlight oficial está na Play Store da Android TV / Google TV. É o caminho mais simples.",
            ["Instale \"Moonlight Game Streaming\" pela Play Store da TV.", "Abra o Moonlight, escolha este PC e digite no NORU o PIN que aparecer."],
            MoonlightUrl),
        TvSystem.SamsungTizen => new TvAdvice(CompatibilityStatus.NotRecommended, "Porte comunitário (instalação manual)",
            "Só existe porte comunitário instalado pelo modo desenvolvedor da Samsung. O NORU não instala nada na TV; considere um aparelho HDMI.",
            [], null),
        TvSystem.Other => new TvAdvice(CompatibilityStatus.Incompatible, "Nenhum",
            "Este sistema não tem Moonlight. Use um aparelho na HDMI com porta de rede: Google TV Streamer, Chromecast com Google TV, NVIDIA Shield TV, Fire TV 4K ou Apple TV 4K.",
            [], MoonlightUrl),
        _ => new TvAdvice(CompatibilityStatus.Unknown, "—", "Escolha o sistema da TV para ver como instalar o Moonlight nela.", [], null),
    };

    /// <summary>Network analysis for streaming to the TV. Bitrate, resolution and FPS are chosen in the Moonlight client;
    /// NORU only checks whether the link and the measured latency can carry them.</summary>
    public static IReadOnlyList<Finding> Analyze(int bitrateMbps, TvSystem system, TvConnection tvConnection, LocalAdapter? pc, PingStats? ping, bool? sameSubnet)
    {
        var list = new List<Finding>();
        if (pc is null) list.Add(new(FindingLevel.Problem, "Nenhuma rede ativa encontrada neste PC.", "real"));
        else if (pc.IsWireless) list.Add(new(FindingLevel.Warning, $"O PC está no Wi-Fi ({pc.Description}). Para jogar na TV, prefira cabo.", "real"));
        else list.Add(new(pc.SpeedMbps >= 1000 ? FindingLevel.Ok : FindingLevel.Info, $"PC no cabo: {pc.Description}, {pc.SpeedMbps} Mbps, IP {pc.Address}.", "real"));

        switch (tvConnection)
        {
            case TvConnection.Ethernet100:
                var share = bitrateMbps / 100.0;
                list.Add(share <= 0.4
                    ? new(FindingLevel.Ok, $"{bitrateMbps} Mbps usam ~{share:P0} da porta de 100 Mbps da TV — suficiente.", "derivado")
                    : share <= 0.5
                        ? new(FindingLevel.Info, $"{bitrateMbps} Mbps usam ~{share:P0} da porta de 100 Mbps: funciona com folga menor. Recomendado até 40 Mbps.", "derivado")
                        : new(FindingLevel.Warning, $"{bitrateMbps} Mbps é muito para a porta de 100 Mbps da TV. Use até 40 Mbps.", "derivado"));
                break;
            case TvConnection.Ethernet1000:
                list.Add(new(FindingLevel.Ok, $"TV no cabo a 1 Gbps: {bitrateMbps} Mbps passam com folga.", "derivado"));
                break;
            case TvConnection.WiFi:
                list.Add(new(FindingLevel.Warning, "TV no Wi-Fi: é a causa mais comum de travadas e atraso. Se puder, ligue a TV no cabo.", "derivado"));
                break;
            default:
                list.Add(new(FindingLevel.Info, "Informe como a TV está ligada à rede (cabo ou Wi-Fi). A maioria das TVs LG tem porta de rede de 100 Mbps.", "derivado"));
                break;
        }

        if (system == TvSystem.LgWebOs && bitrateMbps > 40)
            list.Add(new(FindingLevel.Warning, "O projeto Moonlight TV recomenda 35–40 Mbps nas TVs LG; acima de ~45 Mbps há relatos de problemas.", "documentação"));

        if (sameSubnet == false)
            list.Add(new(FindingLevel.Problem, "A TV não está na mesma rede (sub-rede) que o PC. O Moonlight não vai encontrar o PC sozinho.", "real"));

        if (ping is not null)
        {
            if (ping.Received == 0)
                list.Add(new(FindingLevel.Problem, "A TV não respondeu ao ping. Confira o IP (ligada? mesma rede?). Algumas TVs não respondem a ping mesmo funcionando.", "real"));
            else
            {
                var text = $"Ping até a TV: média {ping.AvgMs:0.#} ms (mín {ping.MinMs:0.#}, máx {ping.MaxMs:0.#}), variação {ping.JitterMs ?? 0:0.#} ms, perda {ping.LossPercent:0.#}%.";
                var bad = ping.LossPercent > 0 || ping.AvgMs > 5 || (ping.JitterMs ?? 0) > 3;
                list.Add(new(bad ? FindingLevel.Warning : FindingLevel.Ok,
                    bad ? text + " Numa rede cabeada o normal é < 2 ms e 0% de perda." : text, "real"));
            }
        }
        return list;
    }
}
