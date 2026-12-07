import { useEffect, useState, type FormEvent } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Navigate, NavLink, Route, Routes, useLocation } from 'react-router-dom'
import { api } from './api/http'
import { Aviso, type Sessao } from './components/dados'
import { AgendasPage, ConsultaDeCotasPage, DistribuicaoDeCotasPage, LiberacaoDeCotasPage, RemanejamentoPage } from './pages/Oferta'
import { AvisosPage } from './pages/Avisos'
import { AlteracoesDeAgendaPage, AtualizacaoDeAgendaPage, ConferenciaDeAgendasPage, ElaboracaoDeAgendaPage, RealocacaoPage } from './pages/Agendas'
import { AlertasPage, DetalhamentoPage, ExportacaoPage, LimiaresPage, MovimentacaoDaFilaPage, OfertaTerritorialPage, PainelPage,
  PerdasPage, ProjecaoDaFilaPage, ScoreEDiagnosticoPage } from './pages/Painel'
import { AvaliacaoPage, FilaDePacientesPage, SolicitacaoPage } from './pages/Regulacao'
import { AtendimentoPage, ComprovantePage, DesmarcacaoPage, MarcacaoPage } from './pages/Marcacao'
import { AjusteDeSolicitacaoPage } from './pages/Ajuste'
import { UsuariosPage } from './pages/Usuarios'
import { IntegracaoPage } from './pages/Integracao'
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
  { caminho: '/agendas', nome: 'Vagas ofertadas', pagina: AgendasPage, perfis: ['GestorGramb', 'GestorGeres', 'OperadorSms', 'OperadorCentral', 'OperadorUe'] },
  { caminho: '/agendas/elaboracao', nome: 'Elaborar agenda', pagina: ElaboracaoDeAgendaPage, perfis: ['OperadorUe'] },
  { caminho: '/agendas/atualizacao', nome: 'Atualizar agenda', pagina: AtualizacaoDeAgendaPage, perfis: ['OperadorUe'] },
  { caminho: '/agendas/conferencia', nome: 'Conferir agendas', pagina: ConferenciaDeAgendasPage, perfis: ['OperadorCentral'] },
  { caminho: '/agendas/alteracoes', nome: 'Alterações de agenda', pagina: AlteracoesDeAgendaPage, perfis: ['OperadorCentral'] },
  { caminho: '/realocacao', nome: 'Realocar pacientes', pagina: RealocacaoPage, perfis: ['OperadorCentral'] },
  { caminho: '/cotas', nome: 'Cotas', pagina: ConsultaDeCotasPage, perfis: ['GestorGramb', 'GestorGeres', 'OperadorSms', 'OperadorCentral', 'Administrador'] },
  { caminho: '/cotas/liberacao', nome: 'Liberar cotas', pagina: LiberacaoDeCotasPage, perfis: ['GestorGramb'] },
  { caminho: '/cotas/distribuicao', nome: 'Distribuir cotas', pagina: DistribuicaoDeCotasPage, perfis: ['GestorGeres'] },
  { caminho: '/cotas/remanejamento', nome: 'Remanejar vagas', pagina: RemanejamentoPage, perfis: ['GestorGramb', 'GestorGeres'] },
  { caminho: '/solicitacoes', nome: 'Solicitações', pagina: SolicitacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/ajustes', nome: 'Ajustar solicitação', pagina: AjusteDeSolicitacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/avaliacoes', nome: 'Avaliações', pagina: AvaliacaoPage, perfis: ['MedicoRegulador'] },
  { caminho: '/fila', nome: 'Fila de pacientes', pagina: FilaDePacientesPage, perfis: ['OperadorSms', 'MedicoRegulador', 'OperadorCentral', 'GestorGramb', 'GestorGeres'] },
  { caminho: '/marcacao', nome: 'Marcação', pagina: MarcacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/comprovantes', nome: 'Comprovantes', pagina: ComprovantePage, perfis: ['OperadorSms'] },
  { caminho: '/desmarcacao', nome: 'Desmarcação', pagina: DesmarcacaoPage, perfis: ['OperadorSms'] },
  { caminho: '/atendimento', nome: 'Atendimento', pagina: AtendimentoPage, perfis: ['OperadorUe'] },
  { caminho: '/usuarios', nome: 'Usuários e perfis', pagina: UsuariosPage, perfis: ['Administrador'] },
  { caminho: '/integracao', nome: 'Integração CMCE', pagina: IntegracaoPage, perfis: ['Administrador'] },
  { caminho: '/avisos', nome: 'Avisos', pagina: AvisosPage, perfis: ['Administrador', 'GestorGramb', 'GestorGeres', 'OperadorSms', 'OperadorCentral', 'OperadorUe', 'MedicoRegulador'] },
]

const nomes: Record<string, string> = {
  OperadorSms: 'Operador da SMS', OperadorUe: 'Operador da unidade', OperadorCentral: 'Operador da Central',
  MedicoRegulador: 'Médico regulador', GestorGramb: 'Gestor GRAMB', GestorGeres: 'Gestor Geres', Administrador: 'Administrador',
}

const modulos = [
  { nome: 'Monitoramento', caminhos: ['/painel', '/alertas', '/limiares'] },
  { nome: 'Oferta ambulatorial', caminhos: ['/agendas', '/cotas'] },
  { nome: 'Regulação', caminhos: ['/solicitacoes', '/ajustes', '/avaliacoes', '/fila'] },
  { nome: 'Agendamento e atendimento', caminhos: ['/marcacao', '/comprovantes', '/desmarcacao', '/realocacao', '/atendimento'] },
  { nome: 'Comunicações', caminhos: ['/avisos'] },
  { nome: 'Administração', caminhos: ['/usuarios', '/integracao'] },
]

function pertenceAoModulo(caminho: string, modulo: (typeof modulos)[number]) {
  return modulo.caminhos.some(prefixo => caminho === prefixo || caminho.startsWith(prefixo + '/'))
}

function Marca() {
  return <div className="identidade"><span className="simbolo-gramb" aria-hidden="true"><i /><i /><i /></span>
    <span className="marca">GRAMB</span></div>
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
  return <main className="login">
    <div className="login-identidade">
      <Marca />
      <div className="login-apresentacao">
        <p className="sobretitulo">Gestão pública de saúde</p>
        <h1>Sistema de Regulação e Gestão da Oferta Ambulatorial</h1>
        <p>Acompanhe a oferta de vagas e o percurso das solicitações, da regulação ao atendimento.</p>
      </div>
      <footer>Protótipo acadêmico <span aria-hidden="true">·</span> POLI/UPE</footer>
    </div>
    <div className="login-acesso">
      <div className="login-formulario">
        <p className="sobretitulo">Ambiente de demonstração</p>
        <h2>Acesso ao sistema</h2>
        <p className="subtitulo">Entre com o usuário e a senha do seu perfil.</p>
        <Aviso erro={erro} />
        <form onSubmit={autenticar}>
          <label>Usuário<input name="login" required autoComplete="username" autoCapitalize="none" spellCheck={false} /></label>
          <label>Senha<input name="senha" type="password" required autoComplete="current-password" /></label>
          <button disabled={enviando}>{enviando ? 'Entrando…' : 'Entrar'}</button>
        </form>
      </div>
    </div>
  </main>
}

function App() {
  const { pathname } = useLocation()
  const [sessao, setSessao] = useState<Sessao | null>()
  const [menuAberto, setMenuAberto] = useState(false)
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
  const moduloAtual = modulos.find(m => pertenceAoModulo(pathname, m))
  const paginaAtual = permitidas.find(r => r.caminho === pathname)
  return <div className="layout">
    <a className="pular" href="#conteudo">Ir para o conteúdo</a>
    <aside className={menuAberto ? 'menu-aberto' : undefined}>
      <div className="cabecalho-menu"><Marca />
        <button className="alternar-menu" type="button" aria-expanded={menuAberto} aria-controls="modulos"
          onClick={() => setMenuAberto(aberto => !aberto)}>{menuAberto ? 'Fechar menu' : 'Menu'}</button>
      </div>
      <nav id="modulos" aria-label="Módulos">{modulos.map(modulo => {
        const paginas = permitidas.filter(r => pertenceAoModulo(r.caminho, modulo))
        return paginas.length > 0 && <div className="grupo-menu" key={modulo.nome}>
          <h2>{modulo.nome}</h2>
          {paginas.map(r => <NavLink key={r.caminho} to={r.caminho} end onClick={() => setMenuAberto(false)}>{r.nome}</NavLink>)}
        </div>
      })}</nav>
    </aside>
    <main id="conteudo" tabIndex={-1}>
      <header className="contexto">
        <div className="trilha"><span>{moduloAtual?.nome}</span>{paginaAtual && <><span aria-hidden="true">/</span><strong>{paginaAtual.nome}</strong></>}</div>
        <div className="perfil"><div><strong>{nomes[sessao.perfil]}</strong><small>{sessao.territorio ?? sessao.login}</small></div>
          <button className="secundario" onClick={sair}>Sair</button></div>
      </header>
      <div className="conteudo-pagina"><Aviso erro={erro} />
      <Routes>{permitidas.map(r => <Route key={r.caminho} path={r.caminho} element={r.caminho === '/painel'
        ? <PainelPage detalhes={gestores.includes(sessao.perfil)} alertas={['GestorGramb', 'GestorGeres'].includes(sessao.perfil)} />
        : <r.pagina />} />)}
        <Route path="*" element={<Navigate to={permitidas[0]?.caminho ?? '/painel'} replace />} /></Routes>
      </div>
    </main>
  </div>
}

createRoot(document.getElementById('root')!).render(<BrowserRouter><App /></BrowserRouter>)
