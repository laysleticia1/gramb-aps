import { useEffect, useState, type FormEvent } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Navigate, NavLink, Route, Routes } from 'react-router-dom'
import { api } from './api/http'
import { Aviso, type Sessao } from './components/dados'
import { AgendasPage, ConsultaDeCotasPage } from './pages/Oferta'
import { AlertasPage, DetalhamentoPage, ExportacaoPage, LimiaresPage, MovimentacaoDaFilaPage, OfertaTerritorialPage, PainelPage,
  PerdasPage, ProjecaoDaFilaPage, ScoreEDiagnosticoPage } from './pages/Painel'
import { AvaliacaoPage, FilaDePacientesPage, SolicitacaoPage } from './pages/Regulacao'
import { AtendimentoPage, ComprovantePage, DesmarcacaoPage, MarcacaoPage } from './pages/Marcacao'
import { AjusteDeSolicitacaoPage } from './pages/Ajuste'
import './style.css'

const gestores = ['GestorGramb', 'GestorGeres', 'Administrador']
const rotas = [
  { caminho: '/painel', nome: 'Painel', pagina: PainelPage, perfis: ['GestorGramb', 'GestorGeres', 'Administrador', 'OperadorCentral', 'OperadorUe', 'MedicoRegulador'] },
  { caminho: '/painel/risco', nome: 'Score e diagnóstico', pagina: ScoreEDiagnosticoPage, perfis: gestores },
  { caminho: '/painel/detalhe', nome: 'Detalhar especialidade', pagina: DetalhamentoPage, perfis: gestores },
  { caminho: '/painel/movimentacao', nome: 'Movimentação da fila', pagina: MovimentacaoDaFilaPage, perfis: gestores },
  { caminho: '/painel/oferta', nome: 'Oferta territorial', pagina: OfertaTerritorialPage, perfis: gestores },
  { caminho: '/painel/perdas', nome: 'Perdas', pagina: PerdasPage, perfis: gestores },
  { caminho: '/painel/projecao', nome: 'Projeção da fila', pagina: ProjecaoDaFilaPage, perfis: gestores },
  { caminho: '/painel/exportacao', nome: 'Exportar painel', pagina: ExportacaoPage, perfis: gestores },
  { caminho: '/alertas', nome: 'Alertas', pagina: AlertasPage, perfis: ['GestorGramb', 'GestorGeres'] },
  { caminho: '/limiares', nome: 'Limiares', pagina: LimiaresPage, perfis: ['GestorGramb'] },
  { caminho: '/agendas', nome: 'Agendas', pagina: AgendasPage, perfis: ['GestorGramb', 'GestorGeres', 'OperadorSms', 'OperadorCentral', 'OperadorUe'] },
  { caminho: '/cotas', nome: 'Cotas', pagina: ConsultaDeCotasPage, perfis: ['GestorGramb', 'GestorGeres', 'OperadorSms', 'OperadorCentral', 'Administrador'] },
  { caminho: '/solicitacoes', nome: 'Solicitações', pagina: SolicitacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/ajustes', nome: 'Ajustar solicitação', pagina: AjusteDeSolicitacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/avaliacoes', nome: 'Avaliações', pagina: AvaliacaoPage, perfis: ['MedicoRegulador'] },
  { caminho: '/fila', nome: 'Fila de pacientes', pagina: FilaDePacientesPage, perfis: ['OperadorSms', 'MedicoRegulador', 'OperadorCentral'] },
  { caminho: '/marcacao', nome: 'Marcação', pagina: MarcacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/comprovantes', nome: 'Comprovantes', pagina: ComprovantePage, perfis: ['OperadorSms'] },
  { caminho: '/desmarcacao', nome: 'Desmarcação', pagina: DesmarcacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/atendimento', nome: 'Atendimento', pagina: AtendimentoPage, perfis: ['OperadorUe'] },
]

const nomes: Record<string, string> = {
  OperadorSms: 'Operador da SMS', OperadorUe: 'Operador da unidade', OperadorCentral: 'Operador da Central',
  MedicoRegulador: 'Médico regulador', GestorGramb: 'Gestor GRAMB', GestorGeres: 'Gestor Geres', Administrador: 'Administrador',
}

function LoginPage({ entrar }: { entrar: (s: Sessao) => void }) {
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  async function autenticar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    setErro(''); setEnviando(true)
    try { entrar(await api<Sessao>('/autenticacao/entrar', Object.fromEntries(new FormData(e.currentTarget)))) }
    catch (e) { setErro((e as Error).message) }
    finally { setEnviando(false) }
  }
  return <main className="login"><section><p className="marca">GRAMB</p><h1>Gestão Ambulatorial</h1>
    <p className="subtitulo">Acesse o ambiente acadêmico de demonstração.</p><Aviso erro={erro} />
    <form onSubmit={autenticar}>
      <label>Usuário<input name="login" required autoComplete="username" /></label>
      <label>Senha<input name="senha" type="password" required autoComplete="current-password" /></label>
      <button disabled={enviando}>Entrar</button>
    </form></section></main>
}

function App() {
  const [sessao, setSessao] = useState<Sessao | null>()
  const [erro, setErro] = useState('')
  const [chave, setChave] = useState(0)
  useEffect(() => {
    const controle = new AbortController()
    const expirar = () => { setErro(''); setSessao(null); setChave(n => n + 1) }
    window.addEventListener('gramb:sessao-expirada', expirar)
    api<Sessao>('/autenticacao/sessao', undefined, controle.signal).then(setSessao).catch(() => {
      if (!controle.signal.aborted) setSessao(null)
    })
    return () => { controle.abort(); window.removeEventListener('gramb:sessao-expirada', expirar) }
  }, [])

  if (sessao === undefined) return <main role="status">Verificando sessão…</main>
  if (!sessao) return <Routes><Route path="/login" element={<LoginPage key={chave} entrar={setSessao} />} />
    <Route path="*" element={<Navigate to="/login" replace />} /></Routes>
  const permitidas = rotas.filter(r => r.perfis.includes(sessao.perfil))
  async function sair() {
    try { await api('/autenticacao/sair', {}); setSessao(null); setErro('') }
    catch (e) { setErro((e as Error).message) }
  }
  return <div className="layout">
    <aside><div className="identidade"><span className="marca">GRAMB</span><span>Gestão Ambulatorial</span></div>
      <nav aria-label="Módulos">{permitidas.map(r => <NavLink key={r.caminho} to={r.caminho} end>{r.nome}</NavLink>)}</nav>
      <div className="perfil"><strong>{nomes[sessao.perfil]}</strong><small>{sessao.territorio ?? sessao.login}</small>
        <button className="secundario" onClick={sair}>Sair</button></div>
    </aside>
    <main><header className="contexto">Ambiente de demonstração</header><Aviso erro={erro} />
      <Routes>{permitidas.map(r => <Route key={r.caminho} path={r.caminho} element={<r.pagina />} />)}
        <Route path="*" element={<Navigate to={permitidas[0]?.caminho ?? '/painel'} replace />} /></Routes>
    </main>
  </div>
}

createRoot(document.getElementById('root')!).render(<BrowserRouter><App /></BrowserRouter>)
