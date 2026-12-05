# GRAMB · Gestão da Oferta Ambulatorial

Protótipo acadêmico da disciplina de Análise e Projeto de Software da POLI/UPE. O fluxo disponível vai da carga simulada do CMCE à solicitação municipal, avaliação médica, fila, marcação, comprovante e desmarcação. Use somente dados fictícios.

## Arquitetura

- `web/` contém a SPA com React 18, TypeScript, Vite e React Router.
- `api/Gramb.Api/` contém os controllers REST, autenticação e validação de entrada com FluentValidation.
- `api/Gramb.Application/` coordena os casos de uso, escopo e auditoria através de interfaces.
- `api/Gramb.Domain/` contém as entidades e regras de transição, vaga e cota.
- `api/Gramb.Infrastructure/` contém persistência EF Core com PostgreSQL 16, migração e simulador CMCE.
- `tests/` contém testes xUnit e um fluxo de integração HTTP.

## Executar sem Docker no Windows

Instale o .NET SDK 8, o Node.js 20 ou superior, npm e PostgreSQL 16. No PostgreSQL, crie um usuário e um banco de desenvolvimento dedicado. Em uma sessão administrativa do `psql`, a opção `\password` pede a senha sem colocá-la na instrução SQL.

```sql
CREATE ROLE gramb LOGIN;
\password gramb
CREATE DATABASE gramb OWNER gramb;
```

Na raiz do repositório, configure o ambiente e execute a API no PowerShell. Substitua os valores pelos do seu ambiente. A API aplica a migração na inicialização e importa a oferta simulada em segundo plano.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Gramb = 'Host=localhost;Database=gramb;Username=gramb;Password=SUA_SENHA_POSTGRES'
$env:GRAMB_DEMO_PASSWORD = 'DEFINA_UMA_SENHA_LOCAL_DE_PELO_MENOS_12_CARACTERES'
$env:GRAMB_JWT_KEY = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
dotnet run --project api/Gramb.Api --urls http://localhost:5080
```

Em outro terminal, na raiz:

```powershell
npm.cmd --prefix web ci
npm.cmd --prefix web run dev
```

Abra `http://localhost:5173`. O Vite encaminha `/api` à porta 5080. Com `sms`, crie uma solicitação fictícia. Entre com `medico` para autorizá-la e volte a `sms` para marcar. Use `gestor` para consultar o painel e `unidade` para registrar um atendimento após o horário agendado. Também existem as contas iniciais `geres`, `central` e `admin`. Todas recebem a senha configurada quando são criadas. Alterar a variável depois da criação das contas mantém os hashes existentes.

## Executar com Docker Compose

Copie `.env.example` para `.env` e preencha as três variáveis. Para a senha do PostgreSQL no Compose, use letras e números para evitar delimitadores da string de conexão. A chave JWT exige pelo menos 32 bytes.

```powershell
Copy-Item .env.example .env
# Edite .env antes de iniciar.
docker compose up --build
```

Execute também os comandos do frontend acima. O Compose é destinado à demonstração local, com a API publicada na interface de loopback. A arquitetura prevê HTTPS com proxy reverso na implantação institucional.

## Testes

```powershell
dotnet build api/Gramb.Api
dotnet test tests/Gramb.Tests
npm.cmd --prefix web run build
npm.cmd --prefix web audit
```

Com a API em execução e um banco exclusivo de testes, execute com a mesma variável `GRAMB_DEMO_PASSWORD` usada no primeiro boot desse banco.

```powershell
node tests/fluxo.mjs
```

O teste de integração cria solicitações fictícias, faz duas requisições concorrentes para a mesma vaga e confere a restituição do saldo e o retorno à fila. Por padrão, usa a API em `localhost:5080`. Defina `GRAMB_TEST_URL` para usar outra porta.

## Limitações da versão acadêmica

O simulador fornece um território e um conjunto fixo de pacientes e especialidades. O painel usa projeções periódicas agregadas. A documentação de arquitetura prevê janelas de carga, reprocessamento manual, indicadores históricos, importação parcial, gestão completa de agendas e cotas e rotinas de ausência automática. Consulte a [matriz de implementação](docs/STATUS_IMPLEMENTACAO.md) para o estado de cada fluxo. A instância de demonstração usa HTTP local, contas de exemplo e um único processo. Use um banco descartável para os testes de integração.

Os PDFs originais permanecem em `docs/` nas cópias locais que os receberam. O Git ignora esses PDFs e o arquivo `.env`.
