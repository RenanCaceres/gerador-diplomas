# Banco de Dados Remoto (PostgreSQL via Docker)

Esta pasta contém a infraestrutura pronta para subir o banco de dados **PostgreSQL 16** do **Gerador de Diplomas** no seu servidor (VPS Linux ou servidor interno), permitindo que múltiplas estações Windows compartilhem o mesmo histórico centralizado com fallback automático para SQLite local quando offline.

## 1. Pré-requisitos no servidor

- Docker + Docker Compose (`docker compose version`)
- Porta TCP `5432` acessível apenas à sua rede/VPN ou protegida via firewall/SSH tunnel

## 2. Subir o banco de dados

No servidor, dentro da pasta `server/`:

```bash
cp .env.server.example .env
nano .env   # Troque POSTGRES_PASSWORD por uma senha forte!
docker compose up -d
```

Verifique se o container subiu saudável:

```bash
docker compose ps
docker compose logs -f postgres
```

O script `init.sql` é executado automaticamente na primeira inicialização e cria a tabela `diplomas_historico` com todos os índices otimizados (RA, aluno, lote/remessa, tipo e data).

## 3. Segurança recomendada

- **Firewall (UFW):** libere a porta `5432` apenas para o(s) IP(s) fixo(s) da secretaria/escritório ou utilize uma VPN (WireGuard/Tailscale):
  ```bash
  sudo ufw allow from SEU_IP_FIXO/32 to any port 5432 proto tcp
  ```
- **Alternativa sem abrir porta pública (Túnel SSH):**
  No computador Windows:
  ```powershell
  ssh -L 5432:127.0.0.1:5432 usuario@seu-servidor
  ```
  E configure no app `postgresql://diplomas_app:SUA_SENHA@127.0.0.1:5432/gerador_diplomas`.

## 4. Conectar o aplicativo Windows e migrar o histórico

1. Abra o **Gerador de Diplomas** no Windows.
2. Vá em **Configurações → Banco de Dados (Servidor)**.
3. Informe a URI de conexão (ou defina `DATABASE_URL` no seu arquivo `.env` local):
   ```text
   postgresql://diplomas_app:SUA_SENHA@IP_DO_SERVIDOR:5432/gerador_diplomas?sslmode=prefer
   ```
4. Clique em **Testar e Salvar Conexão**. O indicador no topo mudará para **PostgreSQL Remoto**.
5. Caso já tenha histórico salvo localmente no SQLite, clique em **Migrar Histórico Local → Servidor** para enviar todos os registros com 1 clique (sem duplicatas).

## 5. Backup rápido no servidor

```bash
docker exec gerador-diplomas-db pg_dump -U diplomas_app gerador_diplomas > backup_diplomas_$(date +%F).sql
```
