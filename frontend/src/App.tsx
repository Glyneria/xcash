import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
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
  if (!response.ok) throw new Error(body?.detail || body?.title || 'Request failed')
  return body
}

function Peso({ value }: { value: string }) {
  return <span>₱{value}</span>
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

  async function load() {
    try {
      const walletResult = await request('/wallet')
      const transactionResult = await request('/wallet/transactions')
      setWallet(walletResult.data)
      setTransactions(transactionResult.data || [])
      setAuthenticated(true)
    } catch {
      setAuthenticated(false)
    }
  }

  useEffect(() => { load() }, [])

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
      await load()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function createQuote(event: FormEvent) {
    event.preventDefault()
    setError(''); setBusy(true)
    try {
      const result = await request('/transfers/quotes', { method: 'POST', body: JSON.stringify({ recipient, amount }) })
      setQuote(result.data)
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function confirmTransfer() {
    setError(''); setBusy(true)
    try {
      const key = crypto.randomUUID()
      await request('/transfers', {
        method: 'POST',
        headers: { 'Idempotency-Key': key },
        body: JSON.stringify({ quoteId: quote.quoteId, description: 'Wallet transfer' }),
      })
      setQuote(null); setRecipient(''); setAmount(''); await load()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  async function logout() {
    await request('/auth/logout', { method: 'POST' }); setAuthenticated(false)
  }

  if (!authenticated) {
    return <main className="auth-page"><section className="brand-panel"><div className="brand-mark">X</div><h1>Xcash</h1><p>Simple money movement.<br/>Protected at every step.</p></section>
      <section className="auth-card"><div className="mobile-brand"><div className="brand-mark">X</div><strong>Xcash</strong></div>
        <h2>{mode === 'login' ? 'Welcome back' : 'Create your wallet'}</h2>
        <p className="subtitle">{mode === 'login' ? 'Sign in to continue' : 'Start with a few basic details'}</p>
        <form onSubmit={submitAuth}>
          {mode === 'register' && <><label>Full name<input name="name" required /></label><label>Mobile number<input name="mobile" placeholder="09XXXXXXXXX" required /></label></>}
          <label>Email address<input name="email" type="email" required /></label>
          <label>Password<input name="password" type="password" required minLength={10} /></label>
          {error && <div className="error" role="alert">{error}</div>}
          <button className="primary" disabled={busy}>{busy ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create wallet'}</button>
        </form>
        <button className="text-button" onClick={() => { setMode(mode === 'login' ? 'register' : 'login'); setError('') }}>
          {mode === 'login' ? 'New to Xcash? Create an account' : 'Already have an account? Sign in'}
        </button>
      </section></main>
  }

  return <main className="app-shell">
    <aside className="sidebar"><div className="brand"><div className="brand-mark">X</div><strong>Xcash</strong></div>
      <nav><button className="nav-active">⌂ <span>Home</span></button><button>⇄ <span>Send</span></button><button>▤ <span>Transactions</span></button><button>♙ <span>Profile</span></button></nav>
      <button className="logout" onClick={logout}>↪ <span>Sign out</span></button>
    </aside>
    <div className="content"><header><div><p className="eyebrow">Good day</p><h1>Your wallet</h1></div><button className="avatar" aria-label="Account">XC</button></header>
      <section className="wallet-card"><div><p>Available balance</p><h2><Peso value={wallet?.available || '0.00'} /></h2></div><div className="wallet-meta"><span>{wallet?.status}</span><code>{wallet?.walletId}</code></div></section>
      <section className="quick-actions"><button onClick={() => document.getElementById('send')?.scrollIntoView()}><b>↗</b><span>Send</span></button><button><b>↓</b><span>Receive</span></button><button><b>＋</b><span>Cash in</span></button><button><b>◎</b><span>Scan QR</span></button><button><b>▦</b><span>Pay bills</span></button></section>
      <div className="main-grid"><section className="panel transactions"><div className="panel-heading"><h2>Recent transactions</h2></div>
        {transactions.length === 0 ? <div className="empty"><div>↗</div><p>No transactions yet</p><span>Your wallet activity will appear here.</span></div> : transactions.map((item) => <article className="transaction" key={item.id}><div className="transaction-icon">↗</div><div><strong>{item.type}</strong><small>{new Date(item.date).toLocaleString('en-PH')}</small></div><div className="transaction-amount"><strong><Peso value={(item.amountCentavos / 100).toFixed(2)} /></strong><span>{item.status}</span></div></article>)}
      </section>
      <section className="panel send-panel" id="send"><div className="panel-heading"><h2>Send money</h2></div>
        {quote ? <div className="review"><p>Review transfer</p><dl><div><dt>Recipient</dt><dd>{quote.recipientName}</dd></div><div><dt>Amount</dt><dd><Peso value={quote.amount} /></dd></div><div><dt>Fee</dt><dd><Peso value={quote.fee} /></dd></div><div><dt>Total deducted</dt><dd><Peso value={quote.total} /></dd></div></dl><button className="primary" onClick={confirmTransfer} disabled={busy}>Confirm transfer</button><button className="text-button" onClick={() => setQuote(null)}>Cancel</button></div> :
        <form onSubmit={createQuote}><label>Recipient<input value={recipient} onChange={e => setRecipient(e.target.value)} placeholder="Mobile number or wallet ID" required /></label><label>Amount<input value={amount} onChange={e => setAmount(e.target.value)} inputMode="decimal" placeholder="0.00" required /></label>{error && <div className="error" role="alert">{error}</div>}<button className="primary" disabled={busy}>Review transfer</button></form>}
      </section></div>
    </div>
  </main>
}

export default App
