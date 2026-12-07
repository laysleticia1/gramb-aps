import { useEffect, useState, type ReactNode } from 'react'
import { api } from '../api/http'

export const formatarData = (valor: string) => new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Recife',
}).format(new Date(valor))

export const nomeEstado = (estado: string) => ({
  AguardandoAvaliacao: 'Aguardando avaliação', Ativa: 'Confirmada', Inativa: 'Inativa', Desmarcada: 'Desmarcada',
  Faltou: 'Faltou', Realizada: 'Realizada',
} as Record<string, string>)[estado] ?? estado

export const nomeSync = (situacao?: string | null) => ({
  Pendente: 'Pendente de sincronização', Enviado: 'Sincronizado com o CMCE', Falhou: 'Falha na sincronização',
} as Record<string, string>)[situacao ?? ''] ?? '—'

const tonsSituacao: Record<string, string> = {
  Aceita: 'verde', Ativa: 'verde', Ativo: 'verde', Autorizada: 'verde', Enviado: 'verde', Realizada: 'verde', Disponivel: 'verde',
  AguardandoAvaliacao: 'amarelo', Enviada: 'amarelo', Pendente: 'amarelo', Retornada: 'amarelo', Devolvida: 'amarelo',
  Falhou: 'vermelho', Faltou: 'vermelho', Rejeitada: 'vermelho',
}

export function Situacao({ valor, rotulo }: { valor?: string | null; rotulo?: string }) {
  if (!valor) return <span className="vazio">—</span>
  return <span className={'faixa faixa-' + (tonsSituacao[valor] ?? 'neutra')}>{rotulo ?? nomeEstado(valor)}</span>
}

/** RN01: valor ausente é "não aplicável" (divisão por zero), nunca zero. */
export const percentual = (valor?: number | null) =>
  valor === null || valor === undefined ? 'N/A' : valor.toLocaleString('pt-BR', { style: 'percent', maximumFractionDigits: 1 })
export const decimal = (valor?: number | null, casas = 2) =>
  valor === null || valor === undefined ? 'N/A' : valor.toLocaleString('pt-BR', { maximumFractionDigits: casas })
export const formatarCompetencia = (valor?: string | null) => valor
  ? new Date(valor + 'T12:00:00').toLocaleDateString('pt-BR', { month: 'short', year: 'numeric' }) : '—'

export function useDados<T>(path: string) {
  // Guarda o caminho de origem: ao trocar de caminho, o render seguinte não pode receber
  // a resposta do caminho anterior (formato diferente), antes de o efeito limpar o estado.
  const [carga, setCarga] = useState<{ path: string; dados: T }>()
  const [erro, setErro] = useState('')
  const [revisao, setRevisao] = useState(0)
  useEffect(() => {
    const controle = new AbortController()
    setErro('')
    setCarga(undefined)
    api<T>(path, undefined, controle.signal).then(dados => setCarga({ path, dados })).catch((e: Error) => {
      if (!controle.signal.aborted) setErro(e.message)
    })
    return () => controle.abort()
  }, [path, revisao])
  return { dados: carga?.path === path ? carga.dados : undefined, erro, recarregar: () => setRevisao(n => n + 1) }
}

export function Aviso({ erro, sucesso }: { erro?: string; sucesso?: string }) {
  if (erro) return <p role="alert" className="aviso erro">{erro}</p>
  if (sucesso) return <p role="status" className="aviso">{sucesso}</p>
  return null
}

export function Tabela({ colunas, linhas, larga = false }: { colunas: string[]; linhas?: ReactNode[][]; larga?: boolean }) {
  if (!linhas) return <p className="carregando" role="status">Carregando…</p>
  if (!linhas.length) return <p className="vazio">Nenhum registro encontrado.</p>
  return <>{larga && <p className="dica-tabela">Se necessário, role a tabela para ver todas as colunas.</p>}
    <div className={larga ? 'tabela tabela-larga' : 'tabela'} role="region" aria-label="Tabela de resultados" tabIndex={0}>
      <table><thead><tr>{colunas.map(c => <th scope="col" key={c}>{c}</th>)}</tr></thead>
        <tbody>{linhas.map((linha, i) => <tr key={i}>{linha.map((celula, j) =>
          <td key={j}>{typeof celula === 'number' ? decimal(celula) : celula}</td>)}</tr>)}</tbody>
      </table>
    </div>
  </>
}

export type Item = { id: string; nome: string }
export type Catalogo = { itens: Item[]; pacientes: (Item & { codigo: string })[] }
export type Sessao = { login: string; perfil: string; territorio?: string }
export type Solicitacao = { id: string; paciente: string; item: string; itemId: string; prioridade: number;
  estado: string; justificativa: string; dadosClinicos: string; motivo?: string; complemento?: string | null }
export type Entrada = { solicitacaoId: string; protocolo: string; itemId: string; item: string; municipio: string;
  prioridade: number; autorizadaEm: string; posicao: number; esperaDias: number }
export type Fila = { total: number; pagina: number; tamanho: number; municipios: string[]; entradas: Entrada[] }
export type Vaga = { id: string; horario: string; itemId: string; item: string; unidade: string; ocupada: boolean }
export type Comprovante = { id: string; paciente: string; item: string; unidade: string; horario: string; situacao: string;
  sincronizacao?: string | null; endereco?: string | null; orientacoes?: string | null }
