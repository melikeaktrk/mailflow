import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { BrowserRouter, NavLink, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { Activity, ArrowDownToLine, ArrowUpFromLine, ArrowUpRight, BarChart3, Bell, ChevronDown, CircleHelp, ContactRound, FileText, LayoutDashboard, LogOut, Mail, Plus, Search, Send, Settings, Users, X } from 'lucide-react'
import { toast, Toaster } from 'sonner'
import { api, setToken } from './api'
import type { Campaign, Contact, DashboardData, EmailAccount, Group } from './types'
import './App.css'

const SendingChart = lazy(() => import('./components/SendingChart'))

type User = { id: number; fullName: string; email: string }

function App() {
  const [user, setUser] = useState<User | null>(null)
  const [checking, setChecking] = useState(true)

  useEffect(() => {
    const token = localStorage.getItem('mailflow.token')
    if (!token) { setChecking(false); return }
    api.get<User>('/api/auth/me').then(({ data }) => setUser(data))
      .catch(() => { setToken(null) })
      .finally(() => setChecking(false))
  }, [])

  if (checking) return <div className="loading-screen"><span className="spinner" /> MailFlow yükleniyor</div>
  return <BrowserRouter><Toaster position="top-right" richColors />
    <Routes>
      <Route path="/login" element={user ? <Navigate to="/" replace /> : <AuthPage onLogin={setUser} />} />
      <Route path="/unsubscribe" element={<UnsubscribePage />} />
      <Route path="/*" element={user ? <Workspace user={user} onLogout={() => { void api.post('/api/auth/logout').finally(() => { setToken(null); setUser(null) }) }} /> : <Navigate to="/login" replace />} />
    </Routes>
  </BrowserRouter>
}

function AuthPage({ onLogin }: { onLogin: (user: User) => void }) {
  const [registering, setRegistering] = useState(false)
  const [busy, setBusy] = useState(false)
  const navigate = useNavigate()
  const submit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const values = Object.fromEntries(new FormData(event.currentTarget).entries())
    setBusy(true)
    try {
      const { data } = await api.post<{ token: string; user: User }>(registering ? '/api/auth/register' : '/api/auth/login', values)
      setToken(data.token); onLogin(data.user); navigate('/')
      toast.success(registering ? 'Hesabınız oluşturuldu' : 'Tekrar hoş geldiniz')
    } catch (error) { toast.error(errorMessage(error)) }
    finally { setBusy(false) }
  }
  return <main className="auth-page"><div className="auth-aside"><div className="brand brand-light"><span className="brand-mark"><Mail size={21} /></span>mailflow</div><div className="auth-message"><span className="eyebrow">E-POSTA PAZARLAMASI, SADECE DAHA İYİ</span><h1>Her gönderimde<br /><em>anlamlı bir bağ</em> kurun.</h1><p>Kampanyalarınızı tek yerden planlayın, yönetin ve sonuçlarını takip edin.</p><div className="auth-proof"><div className="avatar-stack"><i>MK</i><i>AD</i><i>SY</i><i>+</i></div><span>Modern ekiplerin tercihi</span></div></div><div className="auth-footer">© 2026 MailFlow · E-posta iletişimini iyileştirin</div></div>
    <section className="auth-form-wrap"><form className="auth-form" onSubmit={submit}><span className="eyebrow">{registering ? 'ÜCRETSİZ HESAP OLUŞTUR' : 'TEKRAR HOŞ GELDİNİZ'}</span><h2>{registering ? 'Hesabınızı oluşturun' : 'Hesabınıza giriş yapın'}</h2><p className="muted">{registering ? 'MailFlow ile ilk kampanyanızı oluşturmaya başlayın.' : 'Devam etmek için bilgilerinizi girin.'}</p>
      {registering && <label>Ad soyad<input required name="fullName" autoComplete="name" placeholder="Ada Yılmaz" /></label>}
      <label>E-posta adresi<input required name="email" type="email" autoComplete="email" placeholder="siz@sirketiniz.com" /></label>
      <label>Parola<input required name="password" type="password" minLength={registering ? 10 : 1} autoComplete={registering ? 'new-password' : 'current-password'} placeholder={registering ? 'En az 10 karakter' : 'Parolanız'} /></label>
      <button className="button button-primary button-wide" disabled={busy}>{busy ? 'Lütfen bekleyin…' : registering ? 'Hesap oluştur' : 'Giriş yap'} <ArrowUpRight size={17} /></button>
      <p className="auth-switch">{registering ? 'Zaten hesabınız var mı?' : 'MailFlow’da yeni misiniz?'} <button type="button" onClick={() => setRegistering(!registering)}>{registering ? 'Giriş yapın' : 'Hesap oluşturun'}</button></p>
    </form></section></main>
}

const navigation = [
  { label: 'Genel Bakış', path: '/', icon: LayoutDashboard },
  { label: 'Kişiler', path: '/contacts', icon: ContactRound },
  { label: 'Gruplar', path: '/groups', icon: Users },
  { label: 'Kampanyalar', path: '/campaigns', icon: Send },
  { label: 'E-posta şablonları', path: '/templates', icon: FileText },
]

function Workspace({ user, onLogout }: { user: User; onLogout: () => void }) {
  const [search, setSearch] = useState('')
  const location = useLocation()
  const currentLabel = navigation.find(item => item.path === location.pathname)?.label ?? (location.pathname === '/smtp' ? 'SMTP ayarları' : 'Ayarlar')
  return <div className="app-shell"><aside className="sidebar"><NavLink to="/" className="brand"><span className="brand-mark"><Mail size={20} /></span>mailflow<span className="brand-tag">STUDIO</span></NavLink>
    <div className="workspace-pill"><div className="workspace-avatar">{user.fullName.slice(0, 1).toUpperCase()}</div><div><strong>{user.fullName}</strong><small>Çalışma alanım</small></div><ChevronDown size={15} /></div>
    <div className="nav-caption">MENÜ</div><nav className="side-nav">{navigation.map(item => <NavLink key={item.path} to={item.path} end={item.path === '/'} className={({ isActive }) => `nav-link${isActive ? ' active' : ''}`}><item.icon size={18} strokeWidth={1.8} /><span>{item.label}</span></NavLink>)}</nav>
    <div className="nav-caption nav-caption-bottom">YÖNETİM</div><nav className="side-nav"><NavLink to="/smtp" className={({ isActive }) => `nav-link${isActive ? ' active' : ''}`}><Settings size={18} strokeWidth={1.8} /><span>SMTP ayarları</span></NavLink><a className="nav-link" href={`${api.defaults.baseURL}/hangfire`} target="_blank" rel="noreferrer"><Activity size={18} strokeWidth={1.8} /><span>Görev kuyruğu</span></a><button className="nav-link" onClick={() => toast.info('Yardım merkezi yakında')}><CircleHelp size={18} strokeWidth={1.8} /><span>Yardım merkezi</span></button></nav>
    <div className="sidebar-bottom"><div className="plan-card"><div className="plan-icon"><Activity size={17} /></div><strong>MailFlow’a hoş geldiniz</strong><p>Başlamak için kişi listenizi oluşturun.</p><NavLink to="/contacts">Kişi ekle <ArrowUpRight size={13} /></NavLink></div><button className="user-card" onClick={onLogout}><div className="user-avatar">{user.fullName.slice(0, 1).toUpperCase()}</div><span><strong>{user.fullName}</strong><small>{user.email}</small></span><LogOut size={16} /></button></div>
  </aside><main className="main-area"><header className="topbar"><div className="breadcrumb">MailFlow <span>/</span> <strong>{currentLabel}</strong></div><div className="topbar-actions"><label className="global-search"><Search size={16} /><input placeholder="Ara..." value={search} onChange={event => setSearch(event.target.value)} /><kbd>⌘ K</kbd></label><button className="icon-button" aria-label="Bildirimler" onClick={() => toast.info('Yeni bildiriminiz yok')}><Bell size={18} /><i /></button><div className="top-divider" /><div className="top-user"><div className="user-avatar">{user.fullName.slice(0, 1).toUpperCase()}</div><ChevronDown size={14} /></div></div></header>
    <div className="content"><Routes><Route path="/" element={<DashboardPage />} /><Route path="/contacts" element={<ContactsPage search={search} />} /><Route path="/groups" element={<GroupsPage />} /><Route path="/campaigns" element={<CampaignsPage />} /><Route path="/templates" element={<TemplatesPage />} /><Route path="/smtp" element={<SmtpPage />} /><Route path="*" element={<Navigate to="/" replace />} /></Routes></div>
  </main></div>
}

function DashboardPage() {
  const [data, setData] = useState<DashboardData | null>(null)
  const [error, setError] = useState('')
  useEffect(() => { api.get<DashboardData>('/api/dashboard').then(response => setData(response.data)).catch(reason => setError(errorMessage(reason))) }, [])
  if (error) return <ErrorState message={error} />
  if (!data) return <LoadingState />
  const cards = [
    { title: 'Toplam kişi', value: data.totalContacts, icon: ContactRound, note: `${data.activeSubscribers} aktif abone`, tone: 'blue' },
    { title: 'Kampanyalar', value: data.totalCampaigns, icon: Send, note: `${data.scheduledCampaigns} zamanlandı`, tone: 'violet' },
    { title: 'Başarılı gönderim', value: data.sent, icon: Mail, note: 'E-posta günlükleri', tone: 'green' },
    { title: 'Başarısız gönderim', value: data.failed, icon: BarChart3, note: `${data.draftCampaigns} taslak kampanya`, tone: 'orange' },
  ]
  return <><div className="page-heading"><div><span className="eyebrow">{new Intl.DateTimeFormat('tr-TR', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date()).toLocaleUpperCase('tr-TR')}</span><h1>Genel bakış <span className="wave">✦</span></h1><p>İşlerinizin nasıl gittiğine göz atın.</p></div><NavLink to="/campaigns" className="button button-primary"><Plus size={17} /> Kampanya oluştur</NavLink></div>
    <div className="metrics-grid">{cards.map(card => <article className="metric-card" key={card.title}><div className="metric-top"><span>{card.title}</span><i className={`metric-icon ${card.tone}`}><card.icon size={18} /></i></div><div className="metric-value">{card.value.toLocaleString()}</div><div className="metric-note">{card.note}</div></article>)}</div>
    <div className="dashboard-grid"><section className="panel campaign-panel"><div className="panel-heading"><div><h2>Son kampanyalar</h2><p>Gönderim etkinliğinizin özeti</p></div><NavLink to="/campaigns" className="text-link">Tümünü gör <ArrowUpRight size={14} /></NavLink></div>
      {data.recentCampaigns.length ? <div className="table-scroll"><table><thead><tr><th>KAMPANYA</th><th>DURUM</th><th>ALICILAR</th><th>OLUŞTURULMA</th></tr></thead><tbody>{data.recentCampaigns.map(campaign => <tr key={campaign.id}><td><div className="campaign-name"><span className="mail-mini"><Mail size={15} /></span><strong>{campaign.name}</strong></div></td><td><Status status={campaign.status} /></td><td>{campaign.recipientCount}</td><td>{new Date(campaign.createdAt).toLocaleDateString('tr-TR')}</td></tr>)}</tbody></table></div> : <EmptyState title="Henüz kampanya yok" text="İlk e-posta kampanyanızı oluşturup başlayın." action={<NavLink className="button button-secondary" to="/campaigns"><Plus size={15} /> Kampanya oluştur</NavLink>} />}
    </section><section className="panel quick-panel"><div className="panel-heading"><div><h2>Hızlı başlangıç</h2><p>MailFlow’u kullanmaya başlayın</p></div></div><div className="quick-steps"><NavLink to="/contacts"><span className="step-number">01</span><span><strong>Kişi listenizi oluşturun</strong><small>Abonelerinizi ekleyin veya içe aktarın.</small></span><ArrowUpRight size={16} /></NavLink><NavLink to="/smtp"><span className="step-number">02</span><span><strong>E-posta gönderimini ayarlayın</strong><small>SMTP bilgilerinizi güvenle kaydedin.</small></span><ArrowUpRight size={16} /></NavLink><NavLink to="/campaigns"><span className="step-number">03</span><span><strong>İlk kampanyanızı gönderin</strong><small>Bir grup seçin ve mesajınızı yazın.</small></span><ArrowUpRight size={16} /></NavLink></div><div className="tip-box"><span>✦</span><p><strong>İpucu</strong><br />Daha iyi sonuçlar için kişi listenizi gruplara ayırın.</p></div></section>
      <Suspense fallback={<div className="panel loading-state"><span className="spinner" /> Grafik yükleniyor…</div>}><SendingChart sent={data.sent} failed={data.failed} /></Suspense></div>
  </>
}

function ContactsPage({ search }: { search: string }) {
  const [contacts, setContacts] = useState<Contact[]>([])
  const [query, setQuery] = useState(search)
  const [modal, setModal] = useState(false)
  const [busy, setBusy] = useState(false)
  const fileInput = useRef<HTMLInputElement>(null)
  const load = () => api.get<{ items: Contact[] }>('/api/contacts', { params: { q: query } }).then(({ data }) => setContacts(data.items)).catch(reason => toast.error(errorMessage(reason)))
  useEffect(() => { const timer = window.setTimeout(load, 150); return () => window.clearTimeout(timer) }, [query])
  useEffect(() => setQuery(search), [search])
  const create = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true)
    const form = new FormData(event.currentTarget)
    const payload = Object.fromEntries(form.entries())
    try { await api.post('/api/contacts', { ...payload, isActive: form.get('isActive') === 'true', isSubscribed: form.get('isSubscribed') === 'true' }); toast.success('Kişi eklendi'); setModal(false); await load() }
    catch (error) { toast.error(errorMessage(error)) } finally { setBusy(false) }
  }
  const remove = async (contact: Contact) => {
    if (!window.confirm(`${contact.email} kişisini silmek istediğinize emin misiniz?`)) return
    try { await api.delete(`/api/contacts/${contact.id}`); toast.success('Kişi silindi'); await load() } catch (error) { toast.error(errorMessage(error)) }
  }
  const importCsv = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    if (!file) return
    const form = new FormData()
    form.append('file', file)
    try { const { data } = await api.post<{ imported: number; rejected: number }>('/api/contacts/import', form); toast.success(`${data.imported} kişi eklendi, ${data.rejected} satır atlandı`); await load() }
    catch (error) { toast.error(errorMessage(error)) }
    finally { event.target.value = '' }
  }
  return <><PageHeader eyebrow="KİŞİ YÖNETİMİ" title="Kişiler" subtitle="Abonelerinizi yönetin, listenizi büyütün." action={<><button className="button button-secondary" onClick={() => fileInput.current?.click()}><ArrowUpFromLine size={16} /> CSV içe aktar</button><input ref={fileInput} hidden type="file" accept=".csv,text/csv" onChange={importCsv} /><a className="button button-secondary" href={`${api.defaults.baseURL}/api/contacts/export`} onClick={async event => { event.preventDefault(); try { const response = await api.get('/api/contacts/export', { responseType: 'blob' }); const url = URL.createObjectURL(response.data); const link = document.createElement('a'); link.href = url; link.download = 'contacts.csv'; link.click(); URL.revokeObjectURL(url) } catch (error) { toast.error(errorMessage(error)) } }}><ArrowDownToLine size={16} /> Dışa aktar</a><button className="button button-primary" onClick={() => setModal(true)}><Plus size={16} /> Kişi ekle</button></>} />
    <section className="panel"><div className="list-toolbar"><label className="table-search"><Search size={16} /><input value={query} onChange={event => setQuery(event.target.value)} placeholder="İsim veya e-posta ara..." /></label><span className="muted">{contacts.length} kişi</span></div>
    {contacts.length ? <div className="table-scroll"><table><thead><tr><th>KİŞİ</th><th>E-POSTA</th><th>DURUM</th><th>ABONELİK</th><th>EKLENME TARİHİ</th><th /></tr></thead><tbody>{contacts.map(contact => <tr key={contact.id}><td><div className="person-cell"><span className="person-avatar">{contact.firstName.slice(0, 1)}{contact.lastName.slice(0, 1)}</span><strong>{contact.firstName} {contact.lastName}</strong></div></td><td>{contact.email}</td><td><Status status={contact.isActive ? 'Active' : 'Inactive'} /></td><td><Status status={contact.isSubscribed ? 'Subscribed' : 'Unsubscribed'} /></td><td>{new Date(contact.createdAt).toLocaleDateString('tr-TR')}</td><td><button className="table-action danger" onClick={() => remove(contact)} aria-label="Kişiyi sil"><X size={16} /></button></td></tr>)}</tbody></table></div> : <EmptyState title="Kişi bulunamadı" text={query ? 'Aramanızla eşleşen bir kişi yok.' : 'Kişi listenize ilk abonelerinizi ekleyin.'} action={<button className="button button-secondary" onClick={() => setModal(true)}><Plus size={15} /> Kişi ekle</button>} />}
    </section>
    {modal && <Modal title="Yeni kişi ekle" onClose={() => setModal(false)}><form className="form-grid" onSubmit={create}><label>Ad<input required name="firstName" /></label><label>Soyad<input name="lastName" /></label><label className="span-two">E-posta adresi<input required name="email" type="email" /></label><input type="hidden" name="isActive" value="true" /><input type="hidden" name="isSubscribed" value="true" /><div className="modal-actions"><button type="button" className="button button-secondary" onClick={() => setModal(false)}>Vazgeç</button><button className="button button-primary" disabled={busy}>Kişiyi kaydet</button></div></form></Modal>}
  </>
}

function CampaignsPage() {
  const [campaigns, setCampaigns] = useState<Campaign[]>([])
  const [groups, setGroups] = useState<Group[]>([])
  const [modal, setModal] = useState(false)
  const [busy, setBusy] = useState(false)
  const load = () => api.get<Campaign[]>('/api/campaigns').then(({ data }) => setCampaigns(data)).catch(error => toast.error(errorMessage(error)))
  useEffect(() => { void load(); api.get<Group[]>('/api/contact-groups').then(({ data }) => setGroups(data)).catch(() => undefined) }, [])
  const create = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true)
    const form = new FormData(event.currentTarget)
    const scheduled = String(form.get('scheduledAt') ?? '')
    try {
      const intent = (event.nativeEvent as SubmitEvent).submitter as HTMLButtonElement | null
      await api.post('/api/campaigns', { name: form.get('name'), subject: form.get('subject'), htmlContent: form.get('htmlContent'), contactGroupId: form.get('contactGroupId') ? Number(form.get('contactGroupId')) : null, scheduledAt: scheduled ? new Date(scheduled).toISOString() : null, saveAsDraft: intent?.value === 'draft' })
      toast.success(intent?.value === 'draft' ? 'Taslak kaydedildi' : scheduled ? 'Kampanya zamanlandı' : 'Kampanya gönderim kuyruğuna alındı')
      setModal(false); await load()
    } catch (error) { toast.error(errorMessage(error)) } finally { setBusy(false) }
  }
  const cancel = async (campaign: Campaign) => {
    if (!window.confirm(`“${campaign.name}” kampanyasını iptal etmek istiyor musunuz?`)) return
    try { await api.post(`/api/campaigns/${campaign.id}/cancel`); toast.success('Kampanya iptal edildi'); await load() } catch (error) { toast.error(errorMessage(error)) }
  }
  return <><PageHeader eyebrow="KAMPANYA YÖNETİMİ" title="Kampanyalar" subtitle="Oluşturun, zamanlayın ve gönderimlerinizi takip edin." action={<button className="button button-primary" onClick={() => setModal(true)}><Plus size={16} /> Kampanya oluştur</button>} />
    <section className="panel"><div className="list-toolbar"><div><strong>Tüm kampanyalar</strong><p className="muted">Kampanyalarınızın güncel durumu</p></div><span className="muted">{campaigns.length} kampanya</span></div>
      {campaigns.length ? <div className="table-scroll"><table><thead><tr><th>KAMPANYA</th><th>DURUM</th><th>ALICILAR</th><th>GÖNDERİLEN</th><th>OLUŞTURULDU</th><th /></tr></thead><tbody>{campaigns.map(campaign => <tr key={campaign.id}><td><div className="campaign-name"><span className="mail-mini"><Mail size={15} /></span><span><strong>{campaign.name}</strong><small>{campaign.subject}</small></span></div></td><td><Status status={campaign.status} /></td><td>{campaign.recipientCount}</td><td>{campaign.sentCount}</td><td>{new Date(campaign.createdAt).toLocaleDateString('tr-TR')}</td><td>{['Scheduled', 'Draft'].includes(campaign.status) && <button className="table-action danger" onClick={() => cancel(campaign)} aria-label="Kampanyayı iptal et"><X size={16} /></button>}</td></tr>)}</tbody></table></div> : <EmptyState title="Henüz kampanya yok" text="Kişi grubunuzu seçin ve ilk kampanyanızı hazırlayın." action={<button className="button button-primary" onClick={() => setModal(true)}><Plus size={15} /> Kampanya oluştur</button>} />}
    </section>
    {modal && <Modal title="Kampanya oluştur" onClose={() => setModal(false)}><form className="form-grid" onSubmit={create}><label className="span-two">Kampanya adı<input name="name" required placeholder="Örn. Aralık ürün duyurusu" /></label><label className="span-two">E-posta konusu<input name="subject" required placeholder="Bu hafta sizin için..." /></label><label className="span-two">Alıcı grubu<select name="contactGroupId" defaultValue=""><option value="">Tüm aktif aboneler</option>{groups.map(group => <option key={group.id} value={group.id}>{group.name}</option>)}</select></label><label className="span-two">E-posta içeriği<textarea name="htmlContent" required rows={6} defaultValue="<h1>Merhaba {{FirstName}},</h1><p>Size özel haberlerimiz var.</p>" /></label><label className="span-two">Zamanla (bilgisayarının yerel saati; boş bırakınca hemen gönderilir)<input type="datetime-local" name="scheduledAt" /></label><div className="modal-actions"><button type="submit" name="intent" value="draft" className="button button-secondary" disabled={busy}>Taslak kaydet</button><button type="submit" name="intent" value="send" className="button button-primary" disabled={busy}><Send size={15} /> {busy ? 'İşleniyor…' : 'Gönder / zamanla'}</button></div><p className="form-hint span-two">Gönderimden önce SMTP hesabı yapılandırılmış ve en az bir aktif, izinli abone bulunmalıdır.</p></form></Modal>}
  </>
}

function GroupsPage() {
  const [groups, setGroups] = useState<Group[]>([])
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [editingGroup, setEditingGroup] = useState<Group | null>(null)
  const [contacts, setContacts] = useState<Contact[]>([])
  const [memberIds, setMemberIds] = useState<number[]>([])
  const [savingMembers, setSavingMembers] = useState(false)
  const load = () => api.get<Group[]>('/api/contact-groups').then(({ data }) => setGroups(data)).catch(error => toast.error(errorMessage(error)))
  useEffect(() => { void load() }, [])
  const create = async (event: React.FormEvent) => { event.preventDefault(); try { await api.post('/api/contact-groups', { name, description }); setName(''); setDescription(''); toast.success('Grup oluşturuldu'); await load() } catch (error) { toast.error(errorMessage(error)) } }
  const editMembers = async (group: Group) => {
    try {
      const [contactResult, memberResult] = await Promise.all([
        api.get<{ items: Contact[] }>('/api/contacts', { params: { page: 1, pageSize: 100 } }),
        api.get<{ items: Contact[] }>(`/api/contact-groups/${group.id}/contacts`, { params: { page: 1, pageSize: 100 } }),
      ])
      setContacts(contactResult.data.items)
      setMemberIds(memberResult.data.items.map(contact => contact.id))
      setEditingGroup(group)
    } catch (error) { toast.error(errorMessage(error)) }
  }
  const saveMembers = async () => {
    if (!editingGroup) return
    setSavingMembers(true)
    try {
      const currentIds = new Set((await api.get<{ items: Contact[] }>(`/api/contact-groups/${editingGroup.id}/contacts`, { params: { page: 1, pageSize: 100 } })).data.items.map(contact => contact.id))
      await Promise.all(memberIds.filter(id => !currentIds.has(id)).map(id => api.post(`/api/contact-groups/${editingGroup.id}/members/${id}`)))
      await Promise.all([...currentIds].filter(id => !memberIds.includes(id)).map(id => api.delete(`/api/contact-groups/${editingGroup.id}/members/${id}`)))
      toast.success('Grup üyeleri güncellendi')
      setEditingGroup(null)
      await load()
    } catch (error) { toast.error(errorMessage(error)) } finally { setSavingMembers(false) }
  }
  return <><PageHeader eyebrow="KİŞİ YÖNETİMİ" title="Gruplar" subtitle="Abonelerinizi hedefli kampanyalar için düzenleyin." /><section className="panel group-create"><h2>Yeni grup oluştur</h2><form className="inline-form" onSubmit={create}><input required value={name} onChange={event => setName(event.target.value)} placeholder="Grup adı" /><input value={description} onChange={event => setDescription(event.target.value)} placeholder="Açıklama (isteğe bağlı)" /><button className="button button-primary"><Plus size={16} /> Grup ekle</button></form></section><div className="group-grid">{groups.map(group => <article className="group-card" key={group.id}><span className="group-icon"><Users size={20} /></span><h3>{group.name}</h3><p>{group.description || 'Açıklama eklenmedi'}</p><div className="group-meta">{group.memberCount} kişi <span>·</span> oluşturuldu {new Date(group.createdAt).toLocaleDateString('tr-TR')}</div><button className="button button-secondary" onClick={() => void editMembers(group)}>Kişileri yönet</button></article>)}</div>{!groups.length && <EmptyState title="Henüz grup yok" text="Kampanyalarınızı hedeflemek için kişi grupları oluşturun." />}{editingGroup && <Modal title={`${editingGroup.name} · Kişiler`} onClose={() => setEditingGroup(null)}><p className="muted">Kampanya gönderiminde yalnızca bu gruba eklediğiniz aktif ve aboneliği açık kişiler hedeflenir.</p><div className="member-list">{contacts.map(contact => <label key={contact.id} className="check-label"><input type="checkbox" checked={memberIds.includes(contact.id)} onChange={event => setMemberIds(ids => event.target.checked ? [...ids, contact.id] : ids.filter(id => id !== contact.id))} />{contact.firstName} {contact.lastName} · {contact.email}{!contact.isActive || !contact.isSubscribed ? ' (gönderime uygun değil)' : ''}</label>)}{!contacts.length && <p className="muted">Önce Kişiler sayfasından kişi ekleyin.</p>}</div><div className="modal-actions"><button className="button button-secondary" onClick={() => setEditingGroup(null)}>Vazgeç</button><button className="button button-primary" disabled={savingMembers} onClick={() => void saveMembers()}>{savingMembers ? 'Kaydediliyor…' : 'Üyeleri kaydet'}</button></div></Modal>}</>
}

function TemplatesPage() {
  const [templates, setTemplates] = useState<Array<{ id: number; name: string; subject: string; htmlContent: string }>>([])
  const [modal, setModal] = useState(false)
  const load = () => api.get<typeof templates>('/api/email-templates').then(({ data }) => setTemplates(data)).catch(error => toast.error(errorMessage(error)))
  useEffect(() => { void load() }, [])
  const create = async (event: React.FormEvent<HTMLFormElement>) => { event.preventDefault(); try { await api.post('/api/email-templates', Object.fromEntries(new FormData(event.currentTarget).entries())); toast.success('Şablon kaydedildi'); setModal(false); await load() } catch (error) { toast.error(errorMessage(error)) } }
  return <><PageHeader eyebrow="İÇERİK STÜDYOSU" title="E-posta şablonları" subtitle="Mesajlarınızı yeniden kullanabileceğiniz şablonlar hazırlayın." action={<button className="button button-primary" onClick={() => setModal(true)}><Plus size={16} /> Şablon oluştur</button>} /><div className="template-grid">{templates.map(template => <article className="template-card" key={template.id}><div className="template-preview"><div className="preview-toolbar"><i /><i /><i /></div><div className="preview-body"><span className="preview-logo">✦</span><h3>{template.name}</h3><p>{template.htmlContent.replace(/<[^>]+>/g, ' ').slice(0, 95)}</p><span className="preview-button">Devamını keşfet</span></div></div><strong>{template.name}</strong><small>{template.subject}</small></article>)}</div>{!templates.length && <EmptyState title="Henüz şablon yok" text="İlk şablonunuzu oluşturun, HTML içeriği güvenli şekilde temizlenir." action={<button className="button button-secondary" onClick={() => setModal(true)}><Plus size={15} /> Şablon oluştur</button>} />}{modal && <Modal title="E-posta şablonu oluştur" onClose={() => setModal(false)}><form className="form-grid" onSubmit={create}><label className="span-two">Şablon adı<input required name="name" /></label><label className="span-two">E-posta konusu<input required name="subject" /></label><label className="span-two">HTML içeriği<textarea required name="htmlContent" rows={8} defaultValue="<h1>Merhaba {{FirstName}},</h1><p>Mesajınızı buraya yazın.</p>" /></label><div className="modal-actions"><button className="button button-primary">Şablonu kaydet</button></div></form></Modal>}</>
}

function SmtpPage() {
  const [account, setAccount] = useState<EmailAccount | null>(null)
  const [recipient, setRecipient] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => { api.get<EmailAccount | null>('/api/email-accounts').then(({ data }) => setAccount(data)).catch(error => toast.error(errorMessage(error))) }, [])
  const save = async (event: React.FormEvent<HTMLFormElement>) => { event.preventDefault(); setBusy(true); const payload: Record<string, FormDataEntryValue | number | boolean> = Object.fromEntries(new FormData(event.currentTarget).entries()); payload.smtpPort = Number(payload.smtpPort); payload.enableSsl = payload.enableSsl === 'on'; payload.isActive = payload.isActive === 'on'; try { await api.put('/api/email-accounts', payload); toast.success('SMTP ayarları güvenle kaydedildi'); const { data } = await api.get<EmailAccount>('/api/email-accounts'); setAccount(data) } catch (error) { toast.error(errorMessage(error)) } finally { setBusy(false) } }
  const test = async () => { try { const { data } = await api.post<{ message: string }>('/api/email-accounts/test', { recipientEmail: recipient }); toast.success(data.message) } catch (error) { toast.error(errorMessage(error)) } }
  return <><PageHeader eyebrow="GÖNDERİM YAPILANDIRMASI" title="SMTP ayarları" subtitle="E-postalarınızı göndermek için sunucu bağlantınızı yapılandırın." /><div className="settings-layout"><section className="panel settings-panel"><div className="panel-heading"><div><h2>Gönderen hesabı</h2><p>SMTP parolanız şifrelenerek saklanır ve asla tekrar gösterilmez.</p></div></div><form key={`${account?.id ?? 'new'}-${account?.hasPassword ?? false}`} className="form-grid" onSubmit={save}><label>Gönderen adı<input name="senderName" required defaultValue={account?.senderName ?? ''} placeholder="MailFlow" /></label><label>Gönderen e-postası<input name="senderEmail" type="email" required defaultValue={account?.senderEmail ?? ''} placeholder="haber@sirketiniz.com" /></label><label>SMTP sunucusu<input name="smtpHost" required defaultValue={account?.smtpHost ?? ''} placeholder="smtp.sirketiniz.com" /></label><label>SMTP portu<input name="smtpPort" type="number" min="1" max="65535" required defaultValue={account?.smtpPort ?? 587} /></label><label>SMTP kullanıcı adı<input name="smtpUsername" required defaultValue={account?.smtpUsername ?? ''} /></label><label>SMTP parolası<input name="smtpPassword" type="password" autoComplete="new-password" placeholder={account?.hasPassword ? 'Kayıtlı parola korunuyor; değiştirmek için girin' : 'SMTP parolanız'} required={!account?.hasPassword} /></label><label className="check-label"><input type="checkbox" name="enableSsl" defaultChecked={account?.enableSsl ?? true} /> TLS kullan (587: STARTTLS, 465: SSL/TLS)</label><label className="check-label"><input type="checkbox" name="isActive" defaultChecked={account?.isActive ?? true} /> Gönderim için etkin</label><div className="modal-actions"><button className="button button-primary" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Ayarları kaydet'}</button></div></form></section><section className="panel test-panel"><span className="smtp-icon"><Send size={20} /></span><h2>Bağlantıyı test edin</h2><p>Sunucu bilgilerinizi kaydettikten sonra gerçek bir test e-postası gönderin.</p><label>Test alıcısı<input value={recipient} onChange={event => setRecipient(event.target.value)} type="email" placeholder="siz@sirketiniz.com" /></label><button className="button button-secondary button-wide" onClick={test} disabled={!account?.hasPassword || !recipient}>Test e-postası gönder</button><div className="notice-box">Gerçek bir e-posta bu adrese gönderilir. SMTP yapılandırılmadan gönderim yapılmaz.</div></section></div></>
}

function UnsubscribePage() {
  const [message, setMessage] = useState('Abonelikten ayrılma isteğiniz işleniyor…')
  useEffect(() => { const token = new URLSearchParams(window.location.search).get('token'); if (!token) { setMessage('Bağlantı geçersiz.'); return } api.post('/api/unsubscribes', { token }).then(({ data }) => setMessage(data.message)).catch(error => setMessage(errorMessage(error))) }, [])
  return <div className="unsubscribe-page"><div className="brand"><span className="brand-mark"><Mail size={20} /></span>mailflow</div><section className="panel"><h1>Abonelik tercihleri</h1><p>{message}</p></section></div>
}

function PageHeader({ eyebrow, title, subtitle, action }: { eyebrow: string; title: string; subtitle: string; action?: React.ReactNode }) {
  return <div className="page-heading"><div><span className="eyebrow">{eyebrow}</span><h1>{title}</h1><p>{subtitle}</p></div>{action && <div className="heading-actions">{action}</div>}</div>
}
function Status({ status }: { status: string }) {
  const labels: Record<string, string> = { Draft: 'Taslak', Scheduled: 'Zamanlandı', Processing: 'Gönderiliyor', Completed: 'Tamamlandı', Failed: 'Başarısız', Cancelled: 'İptal edildi', Active: 'Aktif', Inactive: 'Pasif', Subscribed: 'Abone', Unsubscribed: 'Ayrılmış' }
  const tone = ['Completed', 'Active', 'Subscribed', 'Sent'].includes(status) ? 'success' : ['Processing', 'Scheduled'].includes(status) ? 'info' : ['Failed', 'Inactive', 'Unsubscribed', 'Cancelled'].includes(status) ? 'danger' : 'neutral'
  return <span className={`status status-${tone}`}><i />{labels[status] ?? status}</span>
}
function Modal({ title, children, onClose }: { title: string; children: React.ReactNode; onClose: () => void }) {
  return <div className="modal-backdrop" onMouseDown={event => { if (event.target === event.currentTarget) onClose() }}><section className="modal"><div className="modal-header"><h2>{title}</h2><button className="icon-button" onClick={onClose} aria-label="Kapat"><X size={18} /></button></div>{children}</section></div>
}
function EmptyState({ title, text, action }: { title: string; text: string; action?: React.ReactNode }) {
  return <div className="empty-state"><span className="empty-icon"><Mail size={21} /></span><h3>{title}</h3><p>{text}</p>{action}</div>
}
function LoadingState() { return <div className="loading-state"><span className="spinner" /> Veriler yükleniyor…</div> }
function ErrorState({ message }: { message: string }) { return <div className="error-state"><strong>Veriler yüklenemedi</strong><p>{message}</p><small>API'nin çalıştığını ve bağlantı ayarlarını kontrol edin.</small></div> }
function errorMessage(error: unknown) {
  if (typeof error === 'object' && error !== null && 'response' in error) {
    const response = error.response
    if (typeof response === 'object' && response !== null && 'data' in response) {
      const payload = response.data
      if (typeof payload === 'object' && payload !== null && 'message' in payload && typeof payload.message === 'string') return payload.message
    }
    return 'İstek tamamlanamadı. Lütfen tekrar deneyin.'
  }
  return 'API sunucusuna ulaşılamadı. Backend bağlantısını kontrol edin.'
}

export default App
