# ⚡ RMTech

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-blue?style=for-the-badge&logo=windows" alt="Platform" />
  <img src="https://img.shields.io/badge/.NET-8.0-purple?style=for-the-badge&logo=dotnet" alt=".NET 8" />
  <img src="https://img.shields.io/badge/UI-WPF%20(XAML)-blueviolet?style=for-the-badge" alt="WPF" />
  <img src="https://img.shields.io/badge/Type-Standalone%20Single--File%20EXE-orange?style=for-the-badge" alt="Portable" />
  <img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="License" />
</p>

O **RMTech** é uma suíte completa de diagnóstico de hardware, telemetria em tempo real, benchmarks de alta fidelidade (CPU e GPU Ray Tracing), otimização de sistema operacional, firewall por aplicativo (WFP) e desinstalador avançado com varredura profunda de sobras residuais (**RevoClean** integrado).

Tudo unificado em um **único aplicativo desktop nativo** para Windows (WPF .NET 8), veloz, responsivo e sem instalador.

---

## ✨ Recursos Principais

### 🔍 Diagnóstico e Telemetria
- **Especificações de Hardware (GPU-Z & CPU-Z style):** Leitura detalhada de CPU, memória RAM por módulo/slot, placa-mãe/BIOS, armazenamento e placa de vídeo (clocks, limites de energia, barramento PCIe, arquitetura, sensores via NVML e LibreHardwareMonitorLib).
- **Saúde dos Discos (S.M.A.R.T.):** Diagnóstico preditivo de SSDs e HDs (temperatura, horas de uso, setores realocados, desgaste e alerta de falhas).
- **Energia:** Bateria, fonte de energia e consumo.
- **Teste de Rede:** Ajuda a descobrir se o lag vem do PC, do Wi-Fi ou do provedor, em cerca de 30 segundos.
- **Overlay para Jogos (Ctrl+Shift+O):** Indicador de FPS, frametime, 1% low, uso e temperaturas de CPU/GPU em jogos sem borda ou janela (via ETW / DXGI).
- **Detector de Gargalo:** Análise em tempo real do equilíbrio térmico e de desempenho entre CPU e GPU.

### 🎮 Jogos
- **Launcher:** Reúne os jogos encontrados no PC e abre cada um com prioridade, plano de energia, placa de vídeo dedicada e opções gráficas próprias.
- **FPS Esperado:** Estima o FPS dos jogos no seu PC por resolução, qualidade gráfica e upscaling (requer chave da API HowManyFPS).

### ⚡ Benchmarks e Stress Test
- **Ray Tracing Benchmark (D3D12 / DXR 1.1):** Benchmark gráfico com compute shaders e hardware ray tracing em tempo real.
- **CPU Benchmark:** Renderizador path tracer determinístico multi-core e single-core.
- **Stress Test de CPU e GPU:** Teste de carga extrema com monitoramento térmico e corte de segurança por temperatura.
- **Overclock:** Limite de energia e teto de clock (undervolt) da GPU, verificador de estabilidade e guia de overclock na BIOS.

### 🛡️ Firewall por Aplicativo (WFP)
- Gerenciamento granular de regras de rede do Windows Filtering Platform: bloqueie o acesso à internet de softwares específicos com um clique.
- **Serviço em segundo plano (opcional):** Por padrão, o app é portátil e não instala nada no Windows. Instale o serviço se quiser que os bloqueios iniciem com o Windows, mesmo com o app fechado.

### 🧹 Desinstalador Avançado (RevoClean Integrado)
- **Suporte Híbrido Completo:** Remove tanto programas clássicos Win32 quanto aplicativos modernos da Microsoft Store (AppX/UWP/MSIX).
- **Varredura Profunda de Sobras (Deep Cleaner):** Localiza arquivos órfãos, pastas temporárias em `AppData`/`ProgramData` e chaves esquecidas no Registro do Windows.
- **3 Níveis de Varredura:** Seguro, Moderado (Recomendado) e Avançado.
- **Desinstalação Forçada:** Permite eliminar programas cujo desinstalador oficial foi danificado ou excluído.
- **Segurança Máxima:** Backup automático do Registro em arquivos `.reg`, envio de sobras para a Lixeira nativa do Windows (`SHFileOperationW`) e criação de Ponto de Restauração em 1 clique.

### 🛠️ Otimização e Ferramentas Maker
- **Otimização de RAM:** Enxuga a memória em espera (ISLC) e processos em segundo plano com um clique.
- **Limpeza:** Remove temporários e caches do Windows, dos navegadores e do Windows Update, dos usuários escolhidos (locais e do AD), com log de cada etapa.
- **Google Drive:** Reinicia o Drive para computador com o cache local limpo, para novo login. **Atenção:** arquivos ainda não enviados para a nuvem são perdidos.
- **Gerenciador de Inicialização:** Ativa/desativa ou remove programas que abrem junto com o Windows.
- **Drivers do PC:** Verifica e instala drivers de vídeo NVIDIA e AMD, procura drivers certificados no Windows Update e faz backup dos drivers instalados.
- **Portas COM e Drivers Seriais (Arduino / ESP32):** Limpa registros fantasmas de portas COM presas e inclui instaladores para drivers CH340, CP2102, FTDI, Prolific e Arduino.

---

## 🚀 Como Executar

1. Baixe o executável pronto na aba [Releases](../../releases): **`RMTech.exe`**.
2. Execute como Administrador (necessário para ler sensores de hardware, gerenciar o firewall WFP e pastas protegidas).
3. Pronto! Não é necessário instalar o .NET ou outras dependências no computador de destino.

Para ver temperatura e consumo da CPU, clique em **CORRIGIR** no menu lateral (uma vez só). O driver PawnIO já vem no executável e não precisa de internet.

### 🔄 Atualizações

O app procura versões novas nas [Releases](../../releases) ao abrir e a cada 6 horas. Quando há uma, aparece o botão **ATUALIZAR** no menu lateral: um clique baixa o arquivo, confere o SHA-256, troca o executável e reabre o app. Para procurar na hora, use **Verificar atualização**, ao lado da versão.

O que mudou em cada versão está em [src/NOVIDADES.md](src/NOVIDADES.md).

---

## 🛠️ Como Compilar a partir do Código-Fonte

### Requisitos
- Windows 10 ou 11 (x64)
- [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0)

### Compilação e Publicação
Para gerar o executável único standalone em `dist/RMTech.exe`:

```batch
src\publicar.bat
```

Ou via CLI:

```bash
dotnet publish src/RMTech.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o dist
```

---

## 📄 Licença

Distribuído sob a licença [MIT](LICENSE). Os drivers de terceiros embutidos (seriais e PawnIO) mantêm as próprias licenças: veja [src/Drivers/LEIA-ME.md](src/Drivers/LEIA-ME.md).
