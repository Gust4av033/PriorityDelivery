import { useCallback, useEffect, useRef, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { api, refreshCsrf } from './api';
import { ErrorBox, Field, Form, Loading, val } from './components';
import { Orders } from './Orders';
import { Vehicles } from './Vehicles';
import { Incidents } from './Incidents';
import { LegalDocuments } from './Legal';
import { TrackingDevices, Notifications } from './Tracking';
import { CatalogPage, Availability, Tariffs, Coverage, Finance, Audit, Users } from './Management';
import { AccountSecurityDialog } from './AccountSecurity';
import { Overview } from './Overview';
import type { Status, User } from './types';

type Page =
  | 'dashboard'
  | 'orders'
  | 'customers'
  | 'couriers'
  | 'vehicles'
  | 'incidents'
  | 'legal'
  | 'tracking'
  | 'notifications'
  | 'availability'
  | 'tariffs'
  | 'coverage'
  | 'finance'
  | 'audit'
  | 'users';
const groups = ['Operación', 'Recursos', 'Administración'] as const;
const descriptions: Partial<Record<Page, string>> = {
  dashboard: 'Pulso operativo, cumplimiento de ventanas y demanda por horario.',
  orders: 'Cada solicitud desde su cotización hasta la custodia, entrega y cierre.',
  tariffs: 'Versiones tarifarias, recargos comerciales, límites de carga y umbrales GPS.',
};
const pages: { id: Page; label: string; icon: string; group: (typeof groups)[number]; admin?: boolean }[] = [
  { id: 'dashboard', label: 'Resumen', icon: '◫', group: 'Operación' },
  { id: 'orders', label: 'Pedidos', icon: '▣', group: 'Operación' },
  { id: 'incidents', label: 'Incidencias', icon: '!', group: 'Operación' },
  { id: 'notifications', label: 'Avisos', icon: '◉', group: 'Operación' },
  { id: 'customers', label: 'Clientes', icon: '◎', group: 'Recursos' },
  { id: 'couriers', label: 'Repartidores', icon: '↗', group: 'Recursos' },
  { id: 'availability', label: 'Disponibilidad', icon: '◷', group: 'Recursos' },
  { id: 'vehicles', label: 'Vehículos', icon: '▱', group: 'Recursos' },
  { id: 'tracking', label: 'Dispositivos GPS', icon: '⌖', group: 'Recursos' },
  { id: 'tariffs', label: 'Tarifas', icon: '≡', group: 'Administración' },
  { id: 'coverage', label: 'Cobertura', icon: '◇', group: 'Administración' },
  { id: 'finance', label: 'Finanzas', icon: '$', group: 'Administración' },
  { id: 'legal', label: 'Documentos legales', icon: '§', group: 'Administración' },
  { id: 'audit', label: 'Auditoría', icon: '⊙', group: 'Administración', admin: true },
  { id: 'users', label: 'Accesos', icon: '⚿', group: 'Administración', admin: true },
];

function Brand() {
  return (
    <>
      <span className="brand-mark" aria-hidden="true">
        P<span>↗</span>
      </span>
      <span className="brand-name">
        Priority<span>Delivery</span>
      </span>
    </>
  );
}

export default function App() {
  const [user, setUser] = useState<User | null>();
  const [page, setPage] = useState<Page>('dashboard');
  const [revision, setRevision] = useState(0);
  const [theme, setTheme] = useState(() => (localStorage.getItem('priority.theme') === 'dark' ? 'dark' : 'light'));
  const [menu, setMenu] = useState(false);
  const [mobile, setMobile] = useState(() => window.matchMedia('(max-width: 760px)').matches);
  const [live, setLive] = useState(false);
  const [sessionError, setSessionError] = useState('');
  const [openOrderId, setOpenOrderId] = useState<string>();
  const [initialOrderStatus, setInitialOrderStatus] = useState<Status>();
  const [accountSecurityOpen, setAccountSecurityOpen] = useState(false);
  const [twoFactorRequired, setTwoFactorRequired] = useState(false);
  const menuToggle = useRef<HTMLButtonElement>(null);
  const menuClose = useRef<HTMLButtonElement>(null);
  const main = useRef<HTMLElement>(null);
  const menuOpen = mobile && menu;
  const refresh = () => setRevision((x) => x + 1);
  function closeMenu() {
    setMenu(false);
    window.requestAnimationFrame(() => menuToggle.current?.focus());
  }
  const navigate = useCallback((next: Page, status?: Status, orderId?: string) => {
    setInitialOrderStatus(status);
    setOpenOrderId(orderId);
    setPage(next);
    setMenu(false);
    window.requestAnimationFrame(() => {
      if (!main.current) return;
      main.current.focus({ preventScroll: true });
      window.scrollTo(0, 0);
    });
  }, []);
  useEffect(() => {
    const query = window.matchMedia('(max-width: 760px)');
    const update = () => {
      setMobile(query.matches);
      if (!query.matches) setMenu(false);
    };
    query.addEventListener('change', update);
    return () => query.removeEventListener('change', update);
  }, []);
  useEffect(() => {
    if (menuOpen) menuClose.current?.focus();
  }, [menuOpen]);
  useEffect(() => {
    document.documentElement.dataset.theme = theme;
    localStorage.setItem('priority.theme', theme);
  }, [theme]);
  useEffect(() => {
    api<User>('/auth/me')
      .then(setUser)
      .catch((e) => {
        setUser(null);
        if (e.status !== 401) setSessionError(e.message);
      });
    const expired = () => {
      setUser(null);
      setMenu(false);
      setAccountSecurityOpen(false);
    };
    window.addEventListener('session-expired', expired);
    return () => window.removeEventListener('session-expired', expired);
  }, []);
  useEffect(() => {
    if (!user) return;
    let cancelled = false;
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/operations')
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Error)
      .build();
    connection.on('operations.changed', refresh);
    connection.onreconnecting(() => setLive(false));
    connection.onreconnected(() => {
      setLive(true);
      refresh();
    });
    connection.onclose(() => setLive(false));
    connection
      .start()
      .then(() => {
        if (!cancelled) setLive(true);
      })
      .catch(() => setLive(false));
    const onFocus = () => refresh();
    window.addEventListener('focus', onFocus);
    const timer = window.setInterval(refresh, 60000);
    return () => {
      cancelled = true;
      void connection.stop();
      window.removeEventListener('focus', onFocus);
      clearInterval(timer);
    };
  }, [user]);
  useEffect(() => {
    const onOpen = (event: Event) => navigate('orders', undefined, (event as CustomEvent<string>).detail);
    window.addEventListener('open-order', onOpen);
    return () => window.removeEventListener('open-order', onOpen);
  }, [navigate]);
  async function login(f: FormData) {
    await refreshCsrf();
    const result = await api<{ twoFactorRequired?: boolean }>('/auth/login', {
      email: val(f, 'email'),
      password: String(f.get('password')),
    });
    if (result.twoFactorRequired) {
      await refreshCsrf();
      setTwoFactorRequired(true);
      return;
    }
    await refreshCsrf();
    setUser(await api<User>('/auth/me'));
    setPage('dashboard');
    setTwoFactorRequired(false);
    setSessionError('');
  }
  async function verifyTwoFactor(form: FormData) {
    await api('/auth/login/twofactor', { code: val(form, 'code') });
    await refreshCsrf();
    setUser(await api<User>('/auth/me'));
    setPage('dashboard');
    setTwoFactorRequired(false);
    setSessionError('');
  }
  const themeToggle = (
    <button
      type="button"
      className="theme-toggle"
      onClick={() => setTheme(theme === 'light' ? 'dark' : 'light')}
      aria-label={theme === 'light' ? 'Activar modo oscuro' : 'Activar modo claro'}
      title={theme === 'light' ? 'Activar modo oscuro' : 'Activar modo claro'}
    >
      <span aria-hidden="true">{theme === 'light' ? '☾' : '☼'}</span>
      <span>{theme === 'light' ? 'Modo oscuro' : 'Modo claro'}</span>
    </button>
  );
  if (user === undefined)
    return (
      <main className="login">
        <Loading />
      </main>
    );
  if (!user)
    return (
      <main className="login">
        <div className="login-theme">{themeToggle}</div>
        <div className="login-layout">
          <div className="login-intro">
            <div className="brand">
              <Brand />
            </div>
            <p className="login-statement">Prioridad, disponibilidad y capacidad de respuesta.</p>
            <p className="login-meta">Uso interno · Horarios de El Salvador · USD</p>
          </div>
          <section className="login-card">
            <h1>{twoFactorRequired ? 'Verifica tu identidad' : 'Acceso administrativo'}</h1>
            {!twoFactorRequired && <p className="muted">Ingresa con tu cuenta de Priority Delivery.</p>}
            <ErrorBox message={sessionError} />
            {!twoFactorRequired ? (
              <Form onSubmit={login} label="Iniciar sesión">
                <Field label="Correo electrónico">
                  <input name="email" type="email" autoComplete="username" required />
                </Field>
                <Field label="Contraseña">
                  <input name="password" type="password" autoComplete="current-password" required />
                </Field>
              </Form>
            ) : (
              <>
                <p className="muted">Confirma el código temporal de tu aplicación autenticadora.</p>
                <Form onSubmit={verifyTwoFactor} label="Verificar autenticador">
                  <Field label="Código del autenticador para iniciar sesión">
                    <input
                      name="code"
                      inputMode="numeric"
                      pattern="[0-9]{6}"
                      maxLength={6}
                      required
                      autoComplete="one-time-code"
                    />
                  </Field>
                </Form>
                <button type="button" onClick={() => setTwoFactorRequired(false)}>
                  Volver al ingreso
                </button>
              </>
            )}
          </section>
        </div>
      </main>
    );
  const isAdmin = user.roles.includes('Admin');
  const canOperate = isAdmin || user.roles.includes('Dispatcher');
  const props = { revision, refresh, canOperate, isAdmin };
  const selected = pages.find((x) => x.id === page)!;
  return (
    <div className="app-shell">
      <a className="skip-link" href="#main" tabIndex={menuOpen ? -1 : undefined}>
        Ir al contenido
      </a>
      {menuOpen && <div className="nav-backdrop" aria-hidden="true" onClick={closeMenu} />}
      <aside
        id="admin-sidebar"
        className={`sidebar${menuOpen ? ' open' : ''}`}
        inert={mobile && !menuOpen}
        aria-hidden={mobile && !menuOpen}
        onKeyDown={(event) => {
          if (menuOpen && event.key === 'Escape' && !event.defaultPrevented) closeMenu();
        }}
      >
        <div className="sidebar-head">
          <a
            className="brand"
            href="#"
            onClick={(event) => {
              event.preventDefault();
              navigate('dashboard');
            }}
          >
            <Brand />
          </a>
          <button
            ref={menuClose}
            type="button"
            className="icon-button menu-close"
            aria-label="Cerrar navegación"
            onClick={closeMenu}
          >
            ×
          </button>
        </div>
        <div className="workspace-label">
          <span>Operaciones internas</span>
          <span>SV</span>
        </div>
        <nav aria-label="Navegación principal">
          {groups.map((group) => (
            <div key={group}>
              <p className="nav-group">{group}</p>
              {pages
                .filter((p) => p.group === group && (!p.admin || isAdmin))
                .map((p) => (
                  <button
                    key={p.id}
                    aria-current={page === p.id ? 'page' : undefined}
                    className={page === p.id ? 'selected' : ''}
                    onClick={() => navigate(p.id)}
                  >
                    <span aria-hidden="true">{p.icon}</span>
                    {p.label}
                  </button>
                ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-bottom">
          <div className="account">
            <div className="avatar" aria-hidden="true">
              {user.email[0].toUpperCase()}
            </div>
            <div className="account-identity">
              <strong title={user.email}>{user.email}</strong>
              <small>{isAdmin ? 'Administrador' : canOperate ? 'Operador' : 'Consulta'}</small>
            </div>
            <button
              className="icon-button"
              title="Seguridad de la cuenta"
              aria-label="Seguridad de la cuenta"
              onClick={() => setAccountSecurityOpen(true)}
            >
              <span aria-hidden="true">⚿</span>
            </button>
            <button
              className="icon-button"
              title="Cerrar sesión"
              aria-label="Cerrar sesión"
              onClick={async () => {
                try {
                  await api('/auth/logout', {});
                  setUser(null);
                  setPage('dashboard');
                  setMenu(false);
                } catch (e) {
                  setSessionError((e as Error).message);
                }
              }}
            >
              <span aria-hidden="true">↪</span>
            </button>
          </div>
        </div>
      </aside>
      <div className="main-shell" inert={menuOpen}>
        <header className="topbar">
          <button
            className="icon-button menu-toggle"
            ref={menuToggle}
            onClick={() => setMenu(true)}
            aria-label="Mostrar navegación"
            aria-expanded={menuOpen}
            aria-controls="admin-sidebar"
          >
            <span aria-hidden="true">☰</span> Menú
          </button>
          <div className="breadcrumb">
            <span>Espacio de trabajo</span>
            <span aria-hidden="true" className="crumb">/</span>
            <strong>{selected.label}</strong>
          </div>
          <div className="top-actions">
            <span className="workspace-region">America/El_Salvador · USD</span>
            <span className={`live${live ? ' online' : ''}`}>
              <i aria-hidden="true" />
              {live ? 'En tiempo real' : 'Cada minuto'}
            </span>
            {themeToggle}
            <button className="icon-button" aria-label="Actualizar datos" title="Actualizar datos" onClick={refresh}>
              <span aria-hidden="true">↻</span>
            </button>
          </div>
        </header>
        <main id="main" ref={main} tabIndex={-1}>
          <ErrorBox message={sessionError} />
          <div className="page-heading">
            <p className="eyebrow">Priority Delivery / {selected.group}</p>
            <h1>{page === 'dashboard' ? 'Vista general' : selected.label}</h1>
            {descriptions[page] && <p className="muted">{descriptions[page]}</p>}
          </div>
          {page === 'dashboard' && (
            <Overview
              revision={revision}
              onOrders={(status) => navigate('orders', status)}
              onAvailability={() => navigate('availability')}
              onOrder={(id) => navigate('orders', undefined, id)}
            />
          )}
          {page === 'orders' && (
            <Orders
              {...props}
              initialStatus={initialOrderStatus}
              initialOrderId={openOrderId}
              onOrderOpened={() => setOpenOrderId(undefined)}
            />
          )}
          {(page === 'customers' || page === 'couriers') && <CatalogPage key={page} kind={page} {...props} />}
          {page === 'availability' && <Availability {...props} />}
          {page === 'vehicles' && <Vehicles {...props} />}
          {page === 'incidents' && <Incidents {...props} />}
          {page === 'tariffs' && <Tariffs {...props} />}
          {page === 'coverage' && <Coverage {...props} />}
          {page === 'finance' && <Finance {...props} />}
          {page === 'legal' && <LegalDocuments {...props} />}
          {page === 'tracking' && <TrackingDevices {...props} />}
          {page === 'notifications' && <Notifications {...props} />}
          {page === 'audit' && <Audit {...props} />}
          {page === 'users' && isAdmin && <Users revision={revision} refresh={refresh} user={user} />}
          <footer className="page-footer">
            <span>Priority Delivery · Uso interno</span>
            <span>Horarios de El Salvador · USD</span>
          </footer>
        </main>
      </div>
      {accountSecurityOpen && (
        <AccountSecurityDialog
          user={user}
          onClose={() => setAccountSecurityOpen(false)}
          onChanged={() => {
            setAccountSecurityOpen(false);
            setPage('dashboard');
            setUser(null);
            setMenu(false);
          }}
        />
      )}
    </div>
  );
}
