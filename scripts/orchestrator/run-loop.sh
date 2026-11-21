#!/usr/bin/env bash
set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$REPO_DIR"

LOCK_FILE="/tmp/tsdm-agy-orchestrator.lock"
LOG_DIR="$REPO_DIR/.orchestrator/logs"
MAX_CYCLES="${MAX_CYCLES:-5}"               # Limite de issues por execução
MAX_CI_RETRIES="${MAX_CI_RETRIES:-2}"       # Tentativas de correção se o CI falhar
AGENT_TIMEOUT="${AGENT_TIMEOUT:-45m}"       # Timeout do agente executor
CI_FIX_TIMEOUT="${CI_FIX_TIMEOUT:-30m}"     # Timeout do agente de correção de CI
REVIEWER_TIMEOUT="${REVIEWER_TIMEOUT:-15m}" # Timeout do agente revisor

mkdir -p "$LOG_DIR"

# 1. Trava para impedir dois orquestradores simultâneos
exec 9>"$LOCK_FILE"
if ! flock -n 9; then
  echo "[ERRO] Já existe um orquestrador rodando neste repositório."
  exit 1
fi

cleanup() {
  echo "[INFO] Encerrando orquestrador..."
  pkill -P $$ 2>/dev/null || true
}
trap cleanup EXIT INT TERM

run_agent() {
  local role="$1"
  local prompt="$2"
  local log_file="$3"
  local timeout_dur="${4:-$AGENT_TIMEOUT}"

  echo "[$(date '+%H:%M:%S')] Iniciando agente ($role, timeout=$timeout_dur)..."
  local exit_code=0
  if timeout --kill-after=30s "$timeout_dur" agy -p "$prompt" 2>&1 | tee "$log_file"; then
    exit_code=0
  else
    exit_code=${PIPESTATUS[0]}
  fi

  if [[ "$exit_code" -eq 124 || "$exit_code" -eq 137 ]]; then
    echo "[$(date '+%H:%M:%S')] [AVISO] Agente ($role) atingiu o timeout ($timeout_dur) e foi encerrado (exit=$exit_code)."
    return 0
  fi

  echo "[$(date '+%H:%M:%S')] Agente ($role) finalizado (exit=$exit_code)."
  return $exit_code
}

ensure_clean_main() {
  if [[ -n "$(git status --porcelain)" ]]; then
    echo "[AVISO] Working tree sujo detectado; salvando stash de segurança antes de trocar para main."
    git stash push -u -m "orchestrator-auto-stash-$(date +%s)"
  fi
  git checkout main
  git pull --ff-only origin main
}

for ((cycle=1; cycle<=MAX_CYCLES; cycle++)); do
  echo "=========================================="
  echo "CICLO $cycle de $MAX_CYCLES - $(date '+%Y-%m-%d %H:%M:%S')"
  echo "=========================================="

  ensure_clean_main

  # Verifica se ainda há issues abertas no repositório
  OPEN_ISSUES=$(gh issue list --state open --limit 1 --json number --jq 'length')
  if [[ "$OPEN_ISSUES" -eq 0 ]]; then
    echo "[CONCLUÍDO] Nenhuma issue aberta restante. Encerrando loop."
    break
  fi

  # Verifica se já existe um PR aberto antes de iniciar novo executor
  EXISTING_PR=$(gh pr list --state open --limit 1 --json number --jq '.[0].number // empty')

  if [[ -z "$EXISTING_PR" ]]; then
    EXEC_LOG="$LOG_DIR/cycle-${cycle}-executor.log"
    run_agent "executor" \
      "Read docs/agent-workflow.md and carry out the task it describes. Stop all background tasks before finishing. When finished and the PR is open, exit immediately." \
      "$EXEC_LOG" \
      "$AGENT_TIMEOUT"
  else
    echo "[INFO] PR #$EXISTING_PR já estava aberto. Retomando fluxo a partir dele."
  fi

  # Confirma se um PR foi aberto
  PR_NUMBER=$(gh pr list --state open --limit 1 --json number --jq '.[0].number // empty')
  if [[ -z "$PR_NUMBER" ]]; then
    echo "[PARADA] O agente executor encerrou, mas nenhum PR aberto foi encontrado (possível bloqueio de milestone ou erro). Verifique $LOG_DIR."
    break
  fi

  # Loop de validação do CI + tentativa de autocorreção
  ci_passed=false
  for ((attempt=1; attempt<=MAX_CI_RETRIES+1; attempt++)); do
    echo "[$(date '+%H:%M:%S')] Aguardando registro e execução dos checks do CI para o PR #$PR_NUMBER (tentativa $attempt)..."
    sleep 10

    CI_EXIT=0
    gh pr checks "$PR_NUMBER" --watch --fail-fast || CI_EXIT=$?

    if [[ "$CI_EXIT" -eq 0 ]]; then
      echo "[OK] Todos os checks do CI passaram no PR #$PR_NUMBER."
      ci_passed=true
      break
    fi

    echo "[FALHA CI] Checks falharam no PR #$PR_NUMBER (exit=$CI_EXIT)."

    if (( attempt > MAX_CI_RETRIES )); then
      echo "[PARADA] Limite de tentativas de correção do CI ($MAX_CI_RETRIES) atingido para o PR #$PR_NUMBER."
      break
    fi

    # Faz checkout na branch do PR para o agente corrigir a falha
    PR_BRANCH=$(gh pr view "$PR_NUMBER" --json headRefName --jq '.headRefName')
    git fetch origin "$PR_BRANCH"
    git checkout "$PR_BRANCH"
    git pull --ff-only origin "$PR_BRANCH"

    FIX_LOG="$LOG_DIR/cycle-${cycle}-ci-fix-pr-${PR_NUMBER}-attempt-${attempt}.log"
    run_agent "ci-fixer" \
      "CI failed on open PR #$PR_NUMBER (branch $PR_BRANCH). Inspect the failing checks with 'gh pr checks $PR_NUMBER' and 'gh run view --log-failed', fix the root cause following docs/agent-workflow.md, run local verification, commit and push to $PR_BRANCH, stop all background tasks, then exit immediately." \
      "$FIX_LOG" \
      "$CI_FIX_TIMEOUT"
  done

  if [[ "$ci_passed" != true ]]; then
    echo "[PARADA] PR #$PR_NUMBER permanece com CI falhando. Intervenção manual necessária."
    break
  fi

  # Volta para main limpa antes de rodar o revisor
  ensure_clean_main

  # Inicia novo agente para revisar e aprovar/mergear o PR
  REV_LOG="$LOG_DIR/cycle-${cycle}-reviewer-pr-${PR_NUMBER}.log"
  run_agent "reviewer" \
    "Read docs/agent-reviewer.md and carry out the review for PR #$PR_NUMBER. Stop all background tasks and exit immediately after posting the review/merge." \
    "$REV_LOG" \
    "$REVIEWER_TIMEOUT"

  # Verifica se o PR foi realmente mergeado/fechado
  STILL_OPEN=$(gh pr view "$PR_NUMBER" --json state --jq '.state')
  if [[ "$STILL_OPEN" == "OPEN" ]]; then
    echo "[PARADA] PR #$PR_NUMBER não foi aprovado/mergeado pelo revisor. Intervenção manual necessária."
    break
  fi

  echo "[OK] PR #$PR_NUMBER aprovado e mergeado. Preparando próximo ciclo..."
  sleep 3
done

echo "Orquestração finalizada."