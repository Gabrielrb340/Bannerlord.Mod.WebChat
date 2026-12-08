# Statecraft

Mod para Mount & Blade II: Bannerlord **v1.5.7**. O jogador e os lordes NPCs investem em projetos que fazem as vilas crescerem.

- **O que o mod faz e todas as configurações:** [docs/FEATURES.pt-BR.md](docs/FEATURES.pt-BR.md) · English: [docs/FEATURES.en.md](docs/FEATURES.en.md)
- **Para modders:** veja [docs/API.md](docs/API.md) e o exemplo em [examples/Statecraft.ExampleAddon](examples/Statecraft.ExampleAddon).
- **Dependências:** Native, SandBoxCore e Sandbox. O MCM v5 é **opcional**: sem ele, a configuração fica em `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.settings.json`.

## Compilar

Requer o .NET SDK 6 ou mais novo (ou VS 2022 / Rider). O caminho do jogo vem de `BANNERLORD_GAME_DIR` ou do caminho padrão da Steam (veja [Directory.Build.props](Directory.Build.props)).

```
dotnet build Statecraft.sln -c Release                      # compila e copia para <jogo>\Modules\Statecraft
dotnet build Statecraft.sln -c Release -p:DeployToGame=false # só compila
```

## Precedência da configuração

```
XML (ModuleData/statecraft_settings.xml) < arquivo JSON (só sem MCM) / MCM global < MCM por save
```

| Camada | Quando vale |
|---|---|
| XML | Base, sempre presente. Os valores são validados na carga. |
| Arquivo JSON | Só quando o MCM não está instalado. É relido a cada campanha carregada. |
| MCM global | Quando o MCM está instalado. |
| MCM por save | Só em configurações marcadas `perSave="true"`, e só com **"Usar configurações próprias neste save"** ligado na tela *Statecraft – Este save*. |

Um valor inválido em qualquer camada é ignorado, com aviso no log, e a camada de baixo vale.

## Estrutura

| Pasta | Conteúdo |
|---|---|
| `src/Statecraft` | Núcleo. **Nunca** referencia o MCM. |
| `src/Statecraft.MCM` | Ponte com o MCM, carregada por reflection só se o MCM estiver presente. |
| `Module/` | `SubModule.xml` e `ModuleData` (configurações e projetos padrão), copiados para o jogo no build. |
| `examples/` | Addon de terceiros de exemplo. Compila junto, mas não é copiado para o jogo. |
