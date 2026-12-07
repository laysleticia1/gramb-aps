import { useState, type FormEvent } from 'react'
import { api } from '../api/http'
import { Aviso, Situacao, Tabela, useDados } from '../components/dados'

type Usuario = { id: string; login: string; nome: string; perfil: string; territorio: string | null; ativo: boolean }
type Opcoes = { perfis: string[]; estaduais: string[]; geres: string[]; municipios: string[]; unidades: string[] }

const nomesPerfil: Record<string, string> = {
  Administrador: 'Administrador', GestorGramb: 'Gestor GRAMB', GestorGeres: 'Gestor Geres', OperadorSms: 'Operador da SMS',
  OperadorCentral: 'Operador da Central', OperadorUe: 'Operador da UE', MedicoRegulador: 'Médico regulador',
}

/** UC10: o Administrador lista, cadastra, edita, inativa e reativa usuários, com perfil e vínculo territorial. */
export function UsuariosPage() {
  const { dados, erro: falha, recarregar } = useDados<Usuario[]>('/usuarios')
  const { dados: opcoes } = useDados<Opcoes>('/usuarios/opcoes')
  const [editando, setEditando] = useState<Usuario | null>()
  const [perfil, setPerfil] = useState('')
  const [erro, setErro] = useState('')
  const [sucesso, setSucesso] = useState('')
  const [enviando, setEnviando] = useState(false)

  const territorios = perfil === 'GestorGeres' ? opcoes?.geres : perfil === 'OperadorSms' ? opcoes?.municipios
    : perfil === 'OperadorUe' ? opcoes?.unidades : undefined
  const rotuloVinculo = perfil === 'GestorGeres' ? 'Geres' : perfil === 'OperadorSms' ? 'Município' : 'Unidade executante'

  function abrir(usuario: Usuario | null) {
    setEditando(usuario); setPerfil(usuario?.perfil ?? ''); setErro(''); setSucesso('')
  }
  async function executar(acao: () => Promise<unknown>, mensagem: string) {
    setErro(''); setSucesso(''); setEnviando(true)
    try { await acao(); setSucesso(mensagem); setEditando(undefined); recarregar() }
    catch (e) { setErro((e as Error).message) } // E1/E2: nada é gravado e o formulário permanece
    finally { setEnviando(false) }
  }
  function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const campos = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>
    const corpo = { login: campos.login, nome: campos.nome, perfil: campos.perfil, territorio: campos.territorio || null,
      senha: campos.senha || null }
    void executar(() => api(editando ? '/usuarios/' + editando.id : '/usuarios', corpo),
      editando ? 'Usuário atualizado.' : 'Usuário cadastrado.')
  }
  function alterarSituacao(u: Usuario) {
    if (u.ativo && !window.confirm(`Inativar ${u.nome}? O acesso será bloqueado imediatamente.`)) return
    void executar(() => api('/usuarios/' + u.id + '/situacao', { ativo: !u.ativo }), u.ativo ? 'Usuário inativado.' : 'Usuário reativado.')
  }

  return <>
    <h1>Usuários e perfis</h1>
    <p className="subtitulo">Perfis estaduais não exigem vínculo; Gestor Geres, Operador da SMS e Operador da UE exigem.</p>
    <Aviso erro={erro || falha} sucesso={sucesso} />
    {editando !== undefined && <section><h2>{editando ? 'Editar ' + editando.login : 'Cadastrar usuário'}</h2>
      <form key={editando?.id ?? 'novo'} onSubmit={salvar}>
        <div className="campos">
          {!editando && <label>Login<input name="login" required minLength={3} maxLength={40} autoComplete="off" /></label>}
          <label>Nome<input name="nome" required maxLength={120} defaultValue={editando?.nome} /></label>
          <label>Perfil<select name="perfil" required value={perfil} onChange={e => setPerfil(e.target.value)}>
            <option value="">Selecione</option>
            {opcoes?.perfis.map(p => <option key={p} value={p}>{nomesPerfil[p] ?? p}</option>)}</select></label>
          {territorios && <label>{rotuloVinculo}<select name="territorio" required defaultValue={editando?.territorio ?? ''}>
            <option value="">Selecione</option>{territorios.map(t => <option key={t} value={t}>{t}</option>)}</select></label>}
          <label>{editando ? 'Nova senha (opcional)' : 'Senha inicial'}<input name="senha" type="password" minLength={12}
            maxLength={256} required={!editando} autoComplete="new-password" /></label>
        </div>
        <div className="acoes"><button disabled={enviando}>Gravar</button>
          <button type="button" className="secundario" onClick={() => setEditando(undefined)}>Cancelar</button></div>
      </form></section>}
    <section><div className="barra"><div><h2>Usuários cadastrados</h2></div>
      <button onClick={() => abrir(null)}>Cadastrar usuário</button></div>
      {!falha && <Tabela colunas={['Login', 'Nome', 'Perfil', 'Vínculo', 'Situação', 'Ações']}
        linhas={dados?.map(u => [u.login, u.nome, nomesPerfil[u.perfil] ?? u.perfil, u.territorio ?? 'Estadual',
          <Situacao valor={u.ativo ? 'Ativo' : 'Inativo'} />,
          <div className="acoes"><button className="secundario" onClick={() => abrir(u)}>Editar</button>
            <button className="secundario" disabled={enviando} onClick={() => alterarSituacao(u)}>{u.ativo ? 'Inativar' : 'Reativar'}</button></div>])} />}
    </section>
  </>
}
