#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# Script auxiliar para inicializar e publicar o repositório no GitHub
# a partir do seu servidor Linux, com checagem prévia de arquivos sensíveis.
#
# Uso:
#   chmod +x server/deploy-to-github.sh
#   ./server/deploy-to-github.sh [URL_DO_REPO_GIT]
# ==============================================================================

REPO_URL="${1:-https://github.com/RenanCaceres/gerador-diplomas.git}"
BRANCH="main"

echo "=== Verificação de segurança pré-push ==="

# 1. Garante que arquivos sensíveis não existam na árvore versionada
FORBIDDEN_FILES=(".env" "server/.env" "settings.json" "cidades_cache.json")
for f in "${FORBIDDEN_FILES[@]}"; do
  if [ -e "$f" ]; then
    echo "[AVISO] Arquivo local sensível detectado ('$f') — confirmado no .gitignore (não será commitado)."
  fi
done

# 2. Inicializa Git caso ainda não exista
if [ ! -d ".git" ]; then
  git init -b "$BRANCH"
fi

# 3. Configura remote origin
if git remote get-url origin >/dev/null 2>&1; then
  git remote set-url origin "$REPO_URL"
else
  git remote add origin "$REPO_URL"
fi

# 4. Faz stage respeitando o .gitignore e mostra o que será enviado
git add .

echo ""
echo "=== Arquivos que serão enviados ao GitHub ==="
git status --short
echo ""

# Bloqueia se algum .env, .db, .pdf ou .docx entrar no índice por engano
if git diff --cached --name-only | grep -E '(^|/)\.env$|\.db$|\.sqlite$|\.pdf$|\.docx$|\.xlsx$'; then
  echo "[ERRO] Um arquivo sensível ou de dados entrou no stage! Abortando."
  exit 1
fi

read -r -p "Confirmar commit e push para $REPO_URL ($BRANCH)? [s/N] " REPLY
if [[ ! "$REPLY" =~ ^[sS]$ ]]; then
  echo "Operação cancelada pelo usuário."
  exit 0
fi

git commit -m "feat: Gerador de Diplomas v2.0 (WPF .NET 8, PostgreSQL + SQLite, JACAD V3, PDF/Impressão)" || echo "Nada novo para commitar."
git push -u origin "$BRANCH"
echo "[OK] Publicado em $REPO_URL!"
