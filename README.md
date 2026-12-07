<p align="center">
  <img src="Assets/app_logo.png" alt="Logo Gerador de Diplomas" width="128" height="128" />
</p>

<h1 align="center">Gerador de Diplomas</h1>

<p align="center">
  Aplicativo desktop Windows (.NET 8 / WPF) independente do pacote Office para emissão, revisão visual, impressão milimétrica, exportação em PDF vetorial e controle histórico de diplomas de graduação com integração à API <strong>SWA.JACAD V3</strong> e banco de dados híbrido <strong>PostgreSQL + SQLite</strong>.
</p>

---

## Principais Recursos

- **100% independente do Microsoft Office:** gera páginas prontas para impressão e PDFs vetoriais diretamente via motor gráfico nativo (`System.Drawing.Common` + `PDFsharp`), sem depender de Word, Excel ou macros VBA.
- **Formato oficial com precisão submilimétrica (`32,00 × 21,40 cm` — Paisagem):**
  - Compensação automática das margens físicas da impressora (`HardMarginX / HardMarginY`).
  - Calibração fina independente em milímetros (`X` e `Y`) para **Frente** e **Verso**.
  - Impressão agrupada por curso/grau em 2 etapas guiadas (Frentes → Virar folhas → Verso × N cópias).
- **Integração com SWA.JACAD (API V3) + Modo Offline:**
  - Busca alunos por Nome, RA, CPF, Curso e Situação acadêmica.
  - Data de expedição sincronizada automaticamente a partir do cadastro do JACAD.
  - Cache local de municípios brasileiros para preenchimento rápido.
  - **Resiliência offline:** se a API do JACAD estiver fora do ar ou sem conexão, o app exibe um alerta claro e permite **inserção manual completa**, salvando normalmente no banco de dados e permitindo impressão/PDF imediatos.
- **Marcação de 2ª VIA:**
  - Checkbox dedicado no painel de revisão para sinalizar **2ª VIA**, imprimindo automaticamente **`2ª VIA`** em **Arial 8pt Negrito** no quadrante reservado da frente do diploma.
- **Banco de Dados Híbrido (PostgreSQL Remoto + SQLite Local):**
  - Suporte nativo a **PostgreSQL remoto** (via `DATABASE_URL` no `.env` ou tela de configurações) com criptografia DPAPI no Windows.
  - **Fallback automático para SQLite local** caso o servidor fique indisponível, com espelhamento local e botão de **Migrar Histórico Local → Servidor** em 1 clique.
  - Infraestrutura pronta em `server/docker-compose.yml` + `server/init.sql`.
- **Histórico, Organização de Pastas e Fluxo de Diligência:**
  - Importa e organiza automaticamente pastas e arquivos `.zip` legados de diplomas (separando **Remessas** e **Diligências** por Curso → Aluno, sem apagar os `.zip` originais).
  - Ao abrir um registro do histórico, o app permite reemitir o modelo ou iniciar o fluxo de **Diligência** com comparativo *Antes → Depois*, validação contra a API do JACAD e suporte a endpoint de escrita opcional (`JACAD_UPDATE_ENDPOINT_URL`).
- **Configuração institucional 100% desacoplada:**
  - Todos os nomes institucionais, assinaturas, textos de verso, portarias por curso, tokens e credenciais ficam fora do código-fonte (em `.env` local e/ou no perfil do usuário Windows com criptografia DPAPI).

---

## Arquitetura do Projeto

```text
gerador-diplomas/
├── Assets/                  # Logo oficial (PNG) e ícone multi-resolução (.ico)
├── Models/                  # AppSettings, CourseMapping, DiplomaRecord, HistoryEntry
├── Services/
│   ├── EnvConfigLoader.cs           # Leitura segura de variáveis .env
│   ├── SettingsService.cs           # Persistência em %LOCALAPPDATA% + criptografia DPAPI
│   ├── HistoryDatabaseService.cs    # Camada híbrida PostgreSQL (Npgsql) + SQLite local
│   ├── JacadApiService.cs           # Cliente HTTP para SWA.JACAD V3 + detecção offline
│   ├── DiplomaLayoutPainter.cs      # Renderização 32,00 × 21,40 cm (Frente, 2ª VIA e Verso)
│   ├── DiplomaOutputService.cs      # Impressão direta no Windows + exportação PDF vetorial
│   ├── DiplomaFolderOrganizerService.cs # Leitura/organização de remessas, diligências e ZIPs
│   └── BrazilianTextRules.cs        # Formatação de datas por extenso, gentílicos e títulos
├── installer/
│   ├── install-windows.ps1          # Instalador Windows (Menu Iniciar, Desktop e Desinstalador)
│   └── GeradorDiplomas.iss          # Template Inno Setup para gerar instalador .exe
├── server/
│   ├── docker-compose.yml           # PostgreSQL 16 Alpine pronto para produção
│   ├── init.sql                     # Schema e índices iniciais do banco
│   ├── .env.server.example          # Modelo de credenciais do servidor DB
│   ├── README-SERVER.md             # Guia completo de deploy do banco no servidor
│   └── deploy-to-github.sh          # Script auxiliar de publicação segura
├── .env.example                     # Modelo completo de variáveis de ambiente
├── .gitignore                       # Bloqueia .env, bancos locais, PDFs, binários e cache
└── GeradorDiplomas.csproj
```

---

## Pré-requisitos

- **Windows 10 ou 11 (x64)**
- **.NET 8 Desktop Runtime** (para executar) ou **.NET 8 SDK** (para compilar)
- *(Opcional)* **Docker + Docker Compose** no servidor caso utilize banco PostgreSQL remoto

---

## Configuração Rápida (`.env`)

1. Copie o arquivo de exemplo para `.env` na raiz do projeto (ou em `%LOCALAPPDATA%\GeradorDiplomas\.env`):
   ```powershell
   Copy-Item .env.example .env
   ```
2. Preencha os dados da sua instituição no `.env`:
   - `JACAD_BASE_URL` e `JACAD_API_TOKEN` (token de integração da API V3)
   - `DATABASE_URL` (opcional — deixe em branco para usar SQLite local)
   - Textos institucionais da Frente, Assinaturas e Verso (`INSTITUTION_*`, `SECRETARY_*`, `DIRECTOR_*`, `VERSO_*`)

> **Segurança:** o arquivo `.env` está listado no `.gitignore` e nunca deve ser versionado. Ao salvar configurações dentro do aplicativo, o token do JACAD e a `DATABASE_URL` são criptografados com **Windows DPAPI (`CurrentUser`)** em `%LOCALAPPDATA%\GeradorDiplomas\settings.json`.

### Permissões recomendadas no SWA.JACAD (API V3)

Para consulta completa no JACAD, habilite as seguintes permissões de leitura para o token/perfil:
- Alunos / Pessoa Física
- Matrículas / Cursos do Aluno
- Dados de Diploma / Colação de Grau
- Cursos da Instituição
- Cidades / Municípios

---

## Compilar e Instalar no Windows

```powershell
# 1. Publicar versão Release (win-x64)
dotnet publish GeradorDiplomas.csproj -c Release -r win-x64 --self-contained false -o publish

# 2. Instalar como aplicativo Windows (Menu Iniciar + Área de Trabalho + Adicionar/Remover Programas)
powershell -ExecutionPolicy Bypass -File .\installer\install-windows.ps1
```

O aplicativo será instalado em `%LOCALAPPDATA%\Programs\GeradorDiplomas\` sem exigir privilégios de administrador, com desinstalador registrado no Painel de Controle / Configurações do Windows.

Para gerar um instalador executável único (`.exe`), abra `installer\GeradorDiplomas.iss` no **Inno Setup 6**.

---

## Banco de Dados Remoto (Servidor)

Para centralizar o histórico de diplomas em um servidor Linux com Docker:

```bash
cd server
cp .env.server.example .env
# Edite server/.env com uma senha forte
docker compose up -d
```

Consulte [server/README-SERVER.md](server/README-SERVER.md) para detalhes de firewall, túnel SSH, backups e migração em 1 clique do SQLite local para o PostgreSQL.

---

## Licença

Uso interno / institucional configurável. Adapte os textos legais, portarias e assinaturas via `.env` ou pela aba **Configurações** do aplicativo.
