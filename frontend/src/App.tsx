import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { QRCodeSVG } from 'qrcode.react'
import './App.css'

const api = '/api/v1'

async function request(path: string, options: RequestInit = {}) {
  const { headers, ...rest } = options
  const response = await fetch(`${api}${path}`, {
    ...rest,
    credentials: 'include',
    headers: {
      'Content-Type': 'application/json',
      ...(headers as Record<string, string> | undefined),
    },
  })
  const body = await response.json().catch(() => null)
  if (!response.ok) {
    const error = new Error(body?.detail || body?.title || 'Request failed') as Error & { status?: number; body?: any }
    error.status = response.status
    error.body = body
    throw error
  }
  return body
}

function Peso({ value }: { value: string }) {
  return <span>₱{value}</span>
}

function TransactionItem({ item }: { item: any }) {
  const received = item.direction === 'Received'
  const title = item.type || (received ? 'Received Money' : 'Send Money')
  const counterpartyLabel = received ? 'From' : 'To'
  const amount = (item.amountCentavos / 100).toFixed(2)

  return <article className={`transaction ${received ? 'transaction-received' : 'transaction-sent'}`}>
    <div className="transaction-icon" aria-hidden="true">{received ? '↙' : '↗'}</div>
    <div className="transaction-details">
      <strong>{title}</strong>
      <small>{new Date(item.date).toLocaleString('en-PH')}</small>
      <span className="transaction-counterparty">{counterpartyLabel}: {item.counterpartyName || 'Unknown user'}</span>
      <small className="transaction-reference">Reference No. {item.referenceNumber || item.id}</small>
    </div>
    <div className="transaction-amount">
      <strong className={received ? 'amount-incoming' : 'amount-outgoing'}>
        {received ? '+' : '−'}<Peso value={amount} />
      </strong>
      <span>{item.status}</span>
    </div>
  </article>
}

function base64UrlEncode(buffer: ArrayBuffer) {
  const bytes = new Uint8Array(buffer)
  let binary = ''
  bytes.forEach(byte => { binary += String.fromCharCode(byte) })
  return btoa(binary).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '')
}

function base64UrlDecode(value: string) {
  const normalized = value.replaceAll('-', '+').replaceAll('_', '/')
  const padded = normalized.padEnd(normalized.length + ((4 - normalized.length % 4) % 4), '=')
  const binary = atob(padded)
  return Uint8Array.from(binary, char => char.charCodeAt(0)).buffer
}

function prepareCredentialOptions(options: any) {
  return {
    ...options,
    challenge: base64UrlDecode(options.challenge),
    user: options.user ? { ...options.user, id: base64UrlDecode(options.user.id) } : undefined,
    excludeCredentials: options.excludeCredentials?.map((credential: any) => ({ ...credential, id: base64UrlDecode(credential.id) })),
    allowCredentials: options.allowCredentials?.map((credential: any) => ({ ...credential, id: base64UrlDecode(credential.id) })),
  }
}

function App() {
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [authenticated, setAuthenticated] = useState(false)
  const [wallet, setWallet] = useState<any>(null)
  const [transactions, setTransactions] = useState<any[]>([])
  const [recipient, setRecipient] = useState('')
  const [amount, setAmount] = useState('')
  const [quote, setQuote] = useState<any>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [page, setPage] = useState<'wallet' | 'send' | 'transactions' | 'profile'>('wallet')
  const [profile, setProfile] = useState<any>(null)
  const [mfaStatus, setMfaStatus] = useState(false)
  const [mfaSecret, setMfaSecret] = useState('')
  const [mfaUri, setMfaUri] = useState('')
  const [mfaCode, setMfaCode] = useState('')
  const [passkeys, setPasskeys] = useState<any[]>([])
  const [passkeyName, setPasskeyName] = useState('My passkey')
  const [mfaRequired, setMfaRequired] = useState(false)
  const [loginEmail, setLoginEmail] = useState('')
  const confirmationKey = useRef<{ quoteId: string; key: string } | null>(null)

  async function load() {
    try {
      const walletResult = await request('/wallet')
      const transactionResult = await request('/wallet/transactions')
      setWallet(walletResult.data)
      setTransactions(transactionResult.data || [])
      setAuthenticated(true)
      setError('')
    } catch (e) {
      const status = (e as Error & { status?: number }).status
      if (status === 401) {
        setAuthenticated(false)
        setWallet(null); setTransactions([]); setProfile(null); setPasskeys([])
      } else {
        setError((e as Error).message)
      }
    }
  }

  useEffect(() => { load() }, [])

  async function loadSecurity() {
    const me = await request('/auth/me')
    const mfa = await request('/auth/mfa/status')
    const passkeyResult = await request('/auth/passkeys')
    setProfile(me.data)
    setMfaStatus(mfa.data.enabled)
    setPasskeys(passkeyResult.data || [])
  }

  async function openProfile() {
    setPage('profile')
    try { await loadSecurity() } catch (e) { setError((e as Error).message) }
  }

  async function beginMfa() {
    setError('')
    try {
      const result = await request('/auth/mfa/enroll', { method: 'POST' })
      setMfaSecret(result.data.secret)
      setMfaUri(result.data.otpauthUri)
    } catch (e) { setError((e as Error).message) }
  }

  async function verifyMfa() {
    setError('')
    try {
      await request('/auth/mfa/verify', { method: 'POST', body: JSON.stringify({ code: mfaCode }) })
      setMfaStatus(true); setMfaCode(''); setMfaSecret(''); setMfaUri('')
    } catch (e) { setError((e as Error).message) }
  }

  async function disableMfa() {
    setError('')
    try {
      await request('/auth/mfa/disable', { method: 'POST', body: JSON.stringify({ code: mfaCode }) })
      setMfaStatus(false); setMfaCode('')
    } catch (e) { setError((e as Error).message) }
  }

  async function beginPasskeyRegistration() {
    setError('')
    try {
      const result = await request('/auth/passkeys/register/options', { method: 'POST' })
      const publicKey = prepareCredentialOptions(result.data.options)
      const credential = await navigator.credentials.create({ publicKey }) as PublicKeyCredential
      if (!credential) throw new Error('Passkey registration was cancelled')
      const response = credential.response as AuthenticatorAttestationResponse
      await request('/auth/passkeys/register/verify', {
        method: 'POST',
        body: JSON.stringify({
          challengeId: result.data.challengeId,
          name: passkeyName,
          attestation: {
            id: credential.id,
            rawId: base64UrlEncode(credential.rawId),
            type: credential.type,
            response: {
              attestationObject: base64UrlEncode(response.attestationObject),
              clientDataJSON: base64UrlEncode(response.clientDataJSON),
            },
          },
        }),
      })
      await loadSecurity()
    } catch (e) { setError((e as Error).message) }
  }

  async function deletePasskey(id: string) {
    setError('')
    try {
      await request(`/auth/passkeys/${id}`, { method: 'DELETE' })
      await loadSecurity()
    } catch (e) { setError((e as Error).message) }
  }

  async function loginWithPasskey(email: string) {
    setError(''); setBusy(true)
    try {
      const result = await request('/auth/passkeys/assertion/options', { method: 'POST', body: JSON.stringify({ email: email || null }) })
      const publicKey = prepareCredentialOptions(result.data.options)
      const credential = await navigator.credentials.get({ publicKey }) as PublicKeyCredential
      if (!credential) throw new Error('Passkey login was cancelled')
      const response = credential.response as AuthenticatorAssertionResponse
      await request('/auth/passkeys/assertion/verify', {
        method: 'POST',
        body: JSON.stringify({
          challengeId: result.data.challengeId,
          assertion: {
            id: credential.id,
            rawId: base64UrlEncode(credential.rawId),
            type: credential.type,
            response: {
              authenticatorData: base64UrlEncode(response.authenticatorData),
              clientDataJSON: base64UrlEncode(response.clientDataJSON),
              signature: base64UrlEncode(response.signature),
              userHandle: response.userHandle ? base64UrlEncode(response.userHandle) : null,
            },
          },
        }),
      })
      setAuthenticated(true)
      await load()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function submitAuth(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setError('')
    setBusy(true)
    try {
      if (mode === 'register') {
        await request('/auth/register', { method: 'POST', body: JSON.stringify({
          fullName: form.get('name'), mobileNumber: form.get('mobile'),
          email: form.get('email'), password: form.get('password'),
        }) })
      } else {
        await request('/auth/login', { method: 'POST', body: JSON.stringify({
          email: form.get('email'), password: form.get('password'),
        }) })
      }
      setAuthenticated(true)
      await load()
    } catch (e) {
      const httpError = e as Error & { status?: number }
      if (httpError.status === 403) setMfaRequired(true)
      setError(httpError.message)
    } finally { setBusy(false) }
  }

  async function createQuote(event: FormEvent) {
    event.preventDefault()
    setError(''); setBusy(true)
    try {
      const result = await request('/transfers/quotes', { method: 'POST', body: JSON.stringify({ recipient, amount }) })
      confirmationKey.current = null
      setQuote(result.data)
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function confirmTransfer() {
    setError(''); setBusy(true)
    try {
      const quoteId = quote?.quoteId as string | undefined
      if (!quoteId) throw new Error('Create a transfer quote before confirming')
      let pendingConfirmation = confirmationKey.current
      if (!pendingConfirmation || pendingConfirmation.quoteId !== quoteId) {
        pendingConfirmation = { quoteId, key: crypto.randomUUID() }
        confirmationKey.current = pendingConfirmation
      }
      await request('/transfers', {
        method: 'POST',
        headers: { 'Idempotency-Key': pendingConfirmation.key },
        body: JSON.stringify({ quoteId, description: 'Wallet transfer' }),
      })
      confirmationKey.current = null
      setQuote(null); setRecipient(''); setAmount(''); await load()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function logout() {
    await request('/auth/logout', { method: 'POST' })
    setAuthenticated(false); setWallet(null); setTransactions([]); setProfile(null); setPasskeys([])
    setQuote(null); setRecipient(''); setAmount(''); setMfaSecret(''); setMfaUri(''); setMfaCode('')
    confirmationKey.current = null
  }

  async function verifyLoginMfa(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(''); setBusy(true)
    try {
      await request('/auth/mfa/login/verify', { method: 'POST', body: JSON.stringify({ code: mfaCode }) })
      setMfaRequired(false); setMfaCode(''); setAuthenticated(true); await load()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  if (!authenticated) {
    return <main className="auth-page"><section className="brand-panel"><div className="brand-mark">X</div><h1>Xcash</h1><p>Simple money movement.<br/>Protected at every step.</p></section>
      <section className="auth-card"><div className="mobile-brand"><div className="brand-mark">X</div><strong>Xcash</strong></div>
        <aside className="demo-notice" role="note" aria-label="Demo project notice">
          <strong>Demo project only</strong>
          <span>This educational portfolio app is not affiliated with GCash, any bank, or financial institution. Do not enter real banking details or real passwords.</span>
        </aside>
        <h2>{mode === 'login' ? 'Welcome back' : 'Create your wallet'}</h2>
        <p className="subtitle">{mode === 'login' ? 'Sign in to continue' : 'Start with a few basic details'}</p>
        {mfaRequired ? <form onSubmit={verifyLoginMfa}>
          <label>Authenticator code<input value={mfaCode} onChange={e => setMfaCode(e.target.value)} inputMode="numeric" autoComplete="one-time-code" required /></label>
          {error && <div className="error" role="alert">{error}</div>}
          <button className="primary" disabled={busy}>{busy ? 'Verifying…' : 'Verify authenticator'}</button>
        </form> : <>
          <form onSubmit={submitAuth}>
            {mode === 'register' && <><label>Full name<input name="name" required /></label><label>Mobile number<input name="mobile" placeholder="09XXXXXXXXX" required /></label></>}
            <label>Email address<input name="email" type="email" value={loginEmail} onChange={e => setLoginEmail(e.target.value)} required /></label>
            <label>Password<input name="password" type="password" required minLength={10} /></label>
            {error && <div className="error" role="alert">{error}</div>}
            <button className="primary" disabled={busy}>{busy ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create wallet'}</button>
          </form>
          {mode === 'login' && <button className="secondary" type="button" onClick={() => loginWithPasskey(loginEmail)} disabled={busy}>Sign in with a passkey</button>}
        </>}
        <button className="text-button" onClick={() => { setMode(mode === 'login' ? 'register' : 'login'); setError(''); setMfaRequired(false) }}>
          {mode === 'login' ? 'New to Xcash? Create an account' : 'Already have an account? Sign in'}
        </button>
      </section></main>
  }

  return <main className="app-shell">
    <aside className="sidebar"><div className="brand"><div className="brand-mark">X</div><strong>Xcash</strong></div>
      <nav><button className={page === 'wallet' ? 'nav-active' : ''} onClick={() => setPage('wallet')}>⌂ <span>Home</span></button><button className={page === 'send' ? 'nav-active' : ''} onClick={() => setPage('send')}>⇄ <span>Send</span></button><button className={page === 'transactions' ? 'nav-active' : ''} onClick={() => setPage('transactions')}>▤ <span>Transactions</span></button><button className={page === 'profile' ? 'nav-active' : ''} onClick={openProfile}>♙ <span>Profile</span></button></nav>
      <button className="logout" onClick={logout}>↪ <span>Sign out</span></button>
    </aside>
    <div className="content"><header><div><p className="eyebrow">Good day</p><h1>{page === 'profile' ? 'Profile and security' : page === 'send' ? 'Send money' : page === 'transactions' ? 'Transactions' : 'Your wallet'}</h1></div><button className="avatar" onClick={openProfile} aria-label="Open account profile">XC</button></header>
      {page === 'wallet' && <>
      <section className="wallet-card">
        <div><p>Available balance</p><h2><Peso value={wallet?.available || '0.00'} /></h2></div><div className="wallet-meta"><span>{wallet?.status}</span><code>{wallet?.walletId}</code></div>
      </section>
      <section className="quick-actions"><button onClick={() => setPage('send')}><b>↗</b><span>Send</span></button><button><b>↓</b><span>Receive</span></button><button><b>＋</b><span>Cash in</span></button></section>
      <section className="panel transactions"><div className="panel-heading panel-heading-action"><h2>Recent transactions</h2><button className="panel-link" onClick={() => setPage('transactions')}>View all</button></div>
        {transactions.length === 0 ? <div className="empty"><div>↗</div><p>No transactions yet</p><span>Your wallet activity will appear here.</span></div> : transactions.slice(0, 5).map((item) => <TransactionItem item={item} key={item.id} />)}
      </section>
      </>}
      {page === 'send' && <section className="panel send-panel"><div className="panel-heading"><h2>Send money</h2></div>
        {quote ? <div className="review"><p>Review transfer</p><dl><div><dt>Recipient</dt><dd>{quote.recipientName}</dd></div><div><dt>Amount</dt><dd><Peso value={quote.amount} /></dd></div><div><dt>Fee</dt><dd><Peso value={quote.fee} /></dd></div><div><dt>Total deducted</dt><dd><Peso value={quote.total} /></dd></div></dl>{error && <div className="error" role="alert">{error}</div>}<button className="primary" onClick={confirmTransfer} disabled={busy}>Confirm transfer</button><button className="text-button" onClick={() => { setQuote(null); setError(''); confirmationKey.current = null }}>Cancel</button></div> :
        <form onSubmit={createQuote}><label>Recipient<input value={recipient} onChange={e => setRecipient(e.target.value)} placeholder="Mobile number or wallet ID" required /></label><label>Amount<input value={amount} onChange={e => setAmount(e.target.value)} inputMode="decimal" placeholder="0.00" required /></label>{error && <div className="error" role="alert">{error}</div>}<button className="primary" disabled={busy}>Review transfer</button></form>}
      </section>}
      {page === 'transactions' && <section className="panel transactions full-transactions"><div className="panel-heading"><h2>Full transaction history</h2></div>
        {transactions.length === 0 ? <div className="empty"><div>↗</div><p>No transactions yet</p><span>Your wallet activity will appear here.</span></div> : transactions.map((item) => <TransactionItem item={item} key={item.id} />)}
      </section>}
      {page === 'profile' && <section className="panel profile-panel">
        <div className="panel-heading"><h2>Profile and security</h2></div>
        <div className="panel-content"><h3>Account details</h3>
          <div className="field"><span className="label">Full name</span><span className="value">{profile?.fullName}</span></div>
          <div className="field"><span className="label">Email address</span><span className="value">{profile?.email}</span></div>
          <div className="field"><span className="label">Mobile number</span><span className="value">{profile?.mobileNumber}</span></div>
          <div className="field"><span className="label">Wallet ID</span><span className="value">{profile?.walletId}</span></div>
        </div>
        <div className="panel-content"><h3>Security</h3>
          <div className="field"><span className="label">MFA status</span><span className="value">{mfaStatus ? 'Enabled' : 'Disabled'}</span></div>
          <div className="field"><span className="label">Passkeys</span><span className="value">{passkeys.length > 0 ? 'Registered' : 'None'}</span></div>
        </div>
        <div className="panel-actions">
          {mfaStatus ? <>
            <label>Authenticator code for disable<input value={mfaCode} onChange={e => setMfaCode(e.target.value)} inputMode="numeric" /></label>
            <button className="text-button" onClick={disableMfa} disabled={busy}>Disable MFA</button>
          </> : <button className="primary" onClick={beginMfa} disabled={busy}>Enable MFA</button>}
          <label>Passkey name<input value={passkeyName} onChange={e => setPasskeyName(e.target.value)} /></label>
          <button className="primary" onClick={beginPasskeyRegistration} disabled={busy}>Register passkey</button>
        </div>
        {mfaSecret && <div className="mfa-setup"><p>Scan this QR code with your authenticator app to set up MFA:</p>
          <QRCodeSVG value={mfaUri} /><p>Or enter the secret key manually:</p><code>{mfaSecret}</code>
          <label>Authenticator code<input value={mfaCode} onChange={e => setMfaCode(e.target.value)} inputMode="numeric" /></label>
          <button className="primary" onClick={verifyMfa} disabled={busy}>Verify and enable MFA</button>
          <button className="text-button" onClick={() => { setMfaSecret(''); setMfaUri('') }}>Cancel</button>
        </div>}
        {passkeys.length > 0 && <div className="passkey-list"><h3>Your passkeys</h3>
          {passkeys.map((passkey) => <div className="passkey-item" key={passkey.id}><span>{passkey.name}</span>
            <button className="text-button" onClick={() => deletePasskey(passkey.id)} disabled={busy}>Remove</button>
          </div>)}
        </div>}
      </section>}
      {mfaRequired && <div className="mfa-login"><h2>Two-factor authentication</h2>
        <p>Enter the code from your authenticator app to continue.</p>
        <form onSubmit={verifyLoginMfa}><label>Authentication code<input value={mfaCode} onChange={e => setMfaCode(e.target.value)} required /></label>
          {error && <div className="error" role="alert">{error}</div>}
          <button className="primary" disabled={busy}>{busy ? 'Verifying…' : 'Verify code'}</button>
        </form>
        <button className="text-button" onClick={() => setMfaRequired(false)}>Cancel</button>
      </div>}
    </div>
  </main>
}

export default App
