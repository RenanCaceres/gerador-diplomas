-- Schema do Histórico de Diplomas para PostgreSQL 16+
CREATE TABLE IF NOT EXISTS diplomas_historico (
    id BIGSERIAL PRIMARY KEY,
    nome TEXT NOT NULL,
    nome_normalizado TEXT NOT NULL,
    ra TEXT NOT NULL DEFAULT '',
    cpf TEXT NOT NULL DEFAULT '',
    id_aluno INTEGER NULL,
    id_perfil INTEGER NULL,
    id_curso_jacad INTEGER NULL,
    curso TEXT NOT NULL DEFAULT '',
    grau TEXT NOT NULL DEFAULT '',
    ptitulo TEXT NOT NULL DEFAULT '',
    pronome TEXT NOT NULL DEFAULT 'o',
    portador TEXT NOT NULL DEFAULT 'portador',
    rg TEXT NOT NULL DEFAULT '',
    naturalidade_cidade TEXT NOT NULL DEFAULT '',
    naturalidade_uf TEXT NOT NULL DEFAULT '',
    estado_extenso TEXT NOT NULL DEFAULT '',
    nascimento_extenso TEXT NOT NULL DEFAULT '',
    conclusao_extenso TEXT NOT NULL DEFAULT '',
    colacao_extenso TEXT NOT NULL DEFAULT '',
    expedicao_extenso TEXT NOT NULL DEFAULT '',
    segunda_via BOOLEAN NOT NULL DEFAULT FALSE,
    tipo_registro TEXT NOT NULL DEFAULT 'Remessa',
    remessa_protocolo TEXT NOT NULL DEFAULT '',
    origem_arquivo TEXT NOT NULL DEFAULT '',
    data_registro TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    observacoes TEXT NOT NULL DEFAULT '',
    campos_alterados_json TEXT NOT NULL DEFAULT '',
    status_jacad TEXT NOT NULL DEFAULT '—',
    parent_id BIGINT NULL
);

CREATE INDEX IF NOT EXISTS idx_hist_nome_norm ON diplomas_historico (nome_normalizado);
CREATE INDEX IF NOT EXISTS idx_hist_remessa ON diplomas_historico (remessa_protocolo);
CREATE INDEX IF NOT EXISTS idx_hist_tipo ON diplomas_historico (tipo_registro);
CREATE INDEX IF NOT EXISTS idx_hist_curso ON diplomas_historico (curso);
CREATE INDEX IF NOT EXISTS idx_hist_dedup ON diplomas_historico (nome_normalizado, lower(curso), lower(grau), lower(remessa_protocolo));
