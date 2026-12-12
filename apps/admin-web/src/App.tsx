import { useEffect, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { api, date, money, refreshCsrf } from './api';
import { Empty, ErrorBox, Field, Form, Loading, Table, useData, val } from './components';
import { Orders } from './Orders';
import { Vehicles } from './Vehicles';
import { Incidents } from './Incidents';
import { LegalDocuments } from './Legal';
import { TrackingDevices, Notifications } from './Tracking';
import { CatalogPage, Availability, Tariffs, Coverage, Finance, Audit, Users } from './Management';
import { modes, type Dashboard, type User } from './types';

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
const pages: { id: Page; label: string; icon: string; group: string; admin?: boolean }[] = [
  { id: 'dashboard', label: 'Resumen', icon: '◫', group: 'OPERACIÓN' },
  { id: 'orders', label: 'Pedidos', icon: '▣', group: 'OPERACIÓN' },
  { id: 'customers', label: 'Clientes', icon: '◎', group: 'OPERACIÓN' },
  { id: 'couriers', label: 'Repartidores', icon: '↗', group: 'OPERACIÓN' },
  { id: 'vehicles', label: 'Vehículos', icon: '▱', group: 'OPERACIÓN' },
  { id: 'incidents', label: 'Incidencias', icon: '!', group: 'OPERACIÓN' },
  { id: 'tracking', label: 'Dispositivos GPS', icon: '⌖', group: 'OPERACIÓN' },
  { id: 'notifications', label: 'Avisos', icon: '◉', group: 'OPERACIÓN' },
  { id: 'availability', label: 'Disponibilidad', icon: '◷', group: 'OPERACIÓN' },
  { id: 'tariffs', label: 'Tarifas', icon: '≡', group: 'ADMINISTRACIÓN' },
  { id: 'coverage', label: 'Cobertura', icon: '◇', group: 'ADMINISTRACIÓN' },
  { id: 'finance', label: 'Finanzas', icon: '$', group: 'ADMINISTRACIÓN' },
  { id: 'legal', label: 'Documentos legales', icon: '§', group: 'ADMINISTRACIÓN' },
  { id: 'audit', label: 'Auditoría', icon: '⊙', group: 'ADMINISTRACIÓN', admin: true },
  { id: 'users', label: 'Accesos', icon: '⚿', group: 'ADMINISTRACIÓN', admin: true },
];
export default function App() {
  const [user, setUser] = useState<User | null>();
  const [page, setPage] = useState<Page>('dashboard');
  const [revision, setRevision] = useState(0);
  const [theme, setTheme] = useState(() => localStorage.getItem('priority.theme') ?? 'light');
  const [menu, setMenu] = useState(false);
  const [mobile, setMobile] = useState(() => window.matchMedia('(max-width: 760px)').matches);
  const [live, setLive] = useState(false);
  const [sessionError, setSessionError] = useState('');
  const refresh = () => setRevision((x) => x + 1);
  useEffect(() => {
    const query = window.matchMedia('(max-width: 760px)');
    const update = () => setMobile(query.matches);
    query.addEventListener('change', update);
    return () => query.removeEventListener('change', update);
  }, []);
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
    const expired = () => setUser(null);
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
  async function login(f: FormData) {
    await api('/auth/login', { email: val(f, 'email'), password: String(f.get('password')) });
    await refreshCsrf();
    setUser(await api<User>('/auth/me'));
    setSessionError('');
  }
  if (user === undefined)
    return (
      <main className="login">
        <Loading />
      </main>
    );
  if (!user)
    return (
      <main className="login">
        <div className="login-brand">
          <div className="brand-mark">
            P<span>↗</span>
          </div>
          <span>
            PRIORITY
            <br />
            <b>DELIVERY</b>
          </span>
        </div>
        <section className="login-card">
          <p className="eyebrow">CENTRO DE OPERACIONES</p>
          <h1>
            Todo comienza
            <br />
            con una prioridad.
          </h1>
          <p className="muted">Accede a tu espacio de administración.</p>
          <ErrorBox message={sessionError} />
          <Form onSubmit={login} label="Iniciar sesión">
            <Field label="Correo electrónico">
              <input name="email" type="email" autoComplete="username" required />
            </Field>
            <Field label="Contraseña">
              <input name="password" type="password" autoComplete="current-password" required />
            </Field>
          </Form>
          <p className="fine">Acceso interno · Solicitudes 24/7, confirmación sujeta a disponibilidad.</p>
        </section>
        <p className="login-footer">SAN SALVADOR · USD · AMERICA/EL_SALVADOR</p>
      </main>
    );
  const isAdmin = user.roles.includes('Admin');
  const canOperate = isAdmin || user.roles.includes('Dispatcher');
  const props = { revision, refresh, canOperate, isAdmin };
  const selected = pages.find((x) => x.id === page)!;
  return (
    <div className="app-shell">
      <a className="skip-link" href="#main">
        Ir al contenido
      </a>
      {mobile && menu && (
        <button className="nav-backdrop" aria-label="Cerrar navegación" onClick={() => setMenu(false)} />
      )}
      <aside
        className={`sidebar ${menu ? 'open' : ''}`}
        inert={mobile && !menu}
        aria-hidden={mobile && !menu}
      >
        <a
          className="brand"
          href="#"
          onClick={(e) => {
            e.preventDefault();
            setPage('dashboard');
          }}
        >
          <div className="brand-mark">
            P<span>↗</span>
          </div>
          <span>
            PRIORITY
            <br />
            <b>DELIVERY</b>
          </span>
        </a>
        <div className="workspace-label">
          OPERACIONES INTERNAS <span>01</span>
        </div>
        <nav aria-label="Navegación principal">
          {['OPERACIÓN', 'ADMINISTRACIÓN'].map((group) => (
            <div key={group}>
              <p className="nav-group">{group}</p>
              {pages
                .filter((p) => p.group === group && (!p.admin || isAdmin))
                .map((p) => (
                  <button
                    key={p.id}
                    aria-current={page === p.id ? 'page' : undefined}
                    className={page === p.id ? 'selected' : ''}
                    onClick={() => {
                      setPage(p.id);
                      setMenu(false);
                    }}
                  >
                    <span aria-hidden="true">{p.icon}</span>
                    {p.label}
                  </button>
                ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-bottom">
          <div className="priority-note">
            Prioridad.
            <br />
            Disponibilidad.
            <br />
            Capacidad de respuesta.
          </div>
          <div className="account">
            <div className="avatar">{user.email[0].toUpperCase()}</div>
            <div>
              <strong>{user.email}</strong>
              <small>{isAdmin ? 'Administrador' : canOperate ? 'Operador' : 'Consulta'}</small>
            </div>
            <button
              className="icon-button"
              title="Cerrar sesión"
              aria-label="Cerrar sesión"
              onClick={async () => {
                try {
                  await api('/auth/logout', {});
                  setUser(null);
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
      <div className="main-shell">
        <header className="topbar">
          <button
            className="icon-button menu-toggle"
            onClick={() => setMenu(!menu)}
            aria-label="Mostrar navegación"
            aria-expanded={menu}
          >
            ☰
          </button>
          <span>
            Espacio de trabajo <span className="crumb">/</span> <strong>{selected.label}</strong>
          </span>
          <div className="top-actions">
            <span className="live">
              <i className={live ? 'online' : ''} />
              {live ? 'En tiempo real' : 'Actualización cada minuto'}
            </span>
            <button
              className="icon-button"
              onClick={() => setTheme(theme === 'light' ? 'dark' : 'light')}
              aria-label={theme === 'light' ? 'Activar modo oscuro' : 'Activar modo claro'}
            >
              {theme === 'light' ? '◐' : '☼'}
            </button>
            <button className="icon-button" aria-label="Actualizar datos" onClick={refresh}>
              ↻
            </button>
          </div>
        </header>
        <main id="main">
          <ErrorBox message={sessionError} />
          <div className="page-heading">
            <div>
              <p className="eyebrow">PRIORITY DELIVERY / {selected.group}</p>
              <h1>{selected.label === 'Resumen' ? 'Vista general' : selected.label}</h1>
              <p className="muted">
                {page === 'dashboard'
                  ? 'La operación, en un solo lugar.'
                  : page === 'orders'
                    ? 'Cada solicitud, desde el primer contacto hasta la entrega.'
                    : 'Control y trazabilidad para cada decisión.'}
              </p>
            </div>
            <span className="environment">FASE 1 · USO INTERNO</span>
          </div>
          {page === 'dashboard' && <Overview {...props} />}
          {page === 'orders' && <Orders {...props} />}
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
          {page === 'users' && <Users />}
          <footer className="page-footer">
            <span>PRIORITY DELIVERY</span>
            <span>Horarios en El Salvador · Importes en USD</span>
          </footer>
        </main>
      </div>
    </div>
  );
}
function Overview({ revision }: { revision: number }) {
  const { data: d, error, loading } = useData<Dashboard>('/dashboard', revision);
  if (!d)
    return (
      <>
        <ErrorBox message={error} />
        {loading && <Loading />}
      </>
    );
  const max = Math.max(1, ...d.demandByHour.map((h) => h.count));
  return (
    <>
      <div className="section-toolbar">
        <span className="muted">Actividad de los últimos 30 días</span>
        <a className="button" href="/api/reports/orders.csv">
          ↓ Exportar pedidos
        </a>
      </div>
      <ErrorBox message={error} />
      <div className="metrics">
        {[
          ['Ingresos registrados', money(d.income), 'Cobros registrados en el período'],
          ['Margen operativo', money(d.margin), `${money(d.costs)} costos · ${money(d.refunds)} reembolsos`],
          ['Pedidos recibidos', d.totalOrders, `${d.activeOrders} servicios activos en total`],
          [
            'Cumplimiento de entrega',
            d.delivered ? `${Math.round((d.onTime / d.delivered) * 100)}%` : '—',
            d.delivered ? `${d.onTime} de ${d.delivered} dentro de ventana` : 'Sin entregas para evaluar',
          ],
        ].map(([label, value, note]) => (
          <section className="metric" key={label}>
            <span>{label}</span>
            <strong>{value}</strong>
            <small>{note}</small>
          </section>
        ))}
      </div>
      <div className="dashboard-grid">
        <section className="panel">
          <div className="panel-heading">
            <h2>Demanda por horario</h2>
            <span className="muted">Hora local</span>
          </div>
          <div
            className="chart"
            role="img"
            aria-label={d.demandByHour.map((x) => `${x.hour} horas: ${x.count} solicitudes`).join('; ')}
          >
            {d.demandByHour.map((h) => (
              <div className="bar-column" key={h.hour}>
                <div className="bar-track">
                  <div
                    className="bar"
                    style={{ height: `${(h.count / max) * 100}%` }}
                    title={`${h.hour}:00 · ${h.count} solicitudes`}
                  />
                </div>
                <span>{h.hour % 3 === 0 ? `${h.hour}h` : ''}</span>
              </div>
            ))}
          </div>
          <p className="fine">Solicitudes recibidas. La recepción permanece abierta 24/7.</p>
        </section>
        <section className="panel operational">
          <h2>Pulso de la operación</h2>
          <div>
            <span>Repartidores disponibles</span>
            <strong>{d.availableCouriers}</strong>
          </div>
          <div>
            <span>Pedidos con incidencias</span>
            <strong>{d.incidents}</strong>
          </div>
          <div>
            <span>Solicitudes perdidas</span>
            <strong>{d.lostRequests}</strong>
          </div>
          <p className="fine">
            La disponibilidad declarada se valida junto a horarios, carga y compromisos al confirmar.
          </p>
        </section>
      </div>
      <section className="panel">
        <div className="panel-heading">
          <h2>Solicitudes recientes</h2>
          <span className="muted">{d.totalOrders} en el período</span>
        </div>
        {d.recentOrders.length ? (
          <Table headers={['Pedido', 'Destinatario', 'Modalidad', 'Recibido', 'Precio aceptado']}>
            {d.recentOrders.map((o) => (
              <tr key={o.id}>
                <td className="mono">{o.reference}</td>
                <td>{o.recipientName}</td>
                <td>{modes[o.mode]}</td>
                <td>{date(o.createdAt)}</td>
                <td>{money(o.acceptedTotal)}</td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Tu operación empieza aquí. Registra un cliente y crea la primera solicitud interna.</Empty>
        )}
      </section>
    </>
  );
}
