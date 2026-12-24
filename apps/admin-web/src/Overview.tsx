import { useState } from 'react';
import { date, money } from './api';
import { Badge, Empty, ErrorBox, Field, Loading, ModeBadge, useData } from './components';
import type { Dashboard, Status } from './types';

export function Overview({
  revision,
  onOrders,
  onAvailability,
  onOrder,
}: {
  revision: number;
  onOrders: (status?: Status) => void;
  onAvailability: () => void;
  onOrder: (id: string) => void;
}) {
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const range = new URLSearchParams();
  if (from) range.set('from', new Date(`${from}T00:00:00-06:00`).toISOString());
  if (to) range.set('to', new Date(`${to}T23:59:00-06:00`).toISOString());
  const query = range.size ? `?${range}` : '';
  const { data, error, loading } = useData<Dashboard>(`/dashboard${query}`, revision);
  const max = Math.max(1, ...(data?.demandByHour.map(({ count }) => count) ?? []));

  return (
    <>
      <section className="panel operation-summary" aria-labelledby="operation-title">
        <div className="panel-heading">
          <h2 id="operation-title">Operación actual</h2>
          <button className="primary" onClick={() => onOrders('PendingConfirmation')}>
            Revisar confirmaciones <span aria-hidden="true">↗</span>
          </button>
        </div>
        <div className="operation-grid">
          <div className="operation-stat">
            <span className="operation-icon" aria-hidden="true">▣</span>
            <div>
              <span>Pedidos activos</span>
              <strong>{data?.activeOrders ?? '—'}</strong>
              <button className="text-button" onClick={() => onOrders()}>Consultar pedidos <span aria-hidden="true">↗</span></button>
            </div>
          </div>
          <div className="operation-stat">
            <span className="operation-icon available" aria-hidden="true">◷</span>
            <div>
              <span>Repartidores disponibles</span>
              <strong>{data?.availableCouriers ?? '—'}</strong>
              <button className="text-button" onClick={onAvailability}>Consultar horarios <span aria-hidden="true">↗</span></button>
            </div>
          </div>
        </div>
        <p className="fine operation-note">
          La disponibilidad declarada se valida junto con el horario, la carga y los compromisos al confirmar.
        </p>
      </section>

      <section aria-labelledby="period-title">
        <div className="section-toolbar report-toolbar">
          <div>
            <h2 id="period-title">Actividad del período</h2>
            <small>{from || to ? 'Intervalo personalizado' : 'Últimos 30 días'}</small>
          </div>
          <div className="filters report-filters">
            <Field label="Desde">
              <input aria-label="Dashboard desde" type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
            </Field>
            <Field label="Hasta">
              <input aria-label="Dashboard hasta" type="date" value={to} onChange={(e) => setTo(e.target.value)} />
            </Field>
            <a className="button" href={`/api/reports/orders.csv${query}`}>
              <span aria-hidden="true">↓</span> Exportar pedidos
            </a>
          </div>
        </div>
        <ErrorBox message={error} />
        {loading && !data && <Loading />}
        {data && (
          <>
            <div className="dashboard-grid">
              <section className="panel recent-panel">
                <div className="panel-heading"><h2>Solicitudes recientes</h2></div>
                {data.recentOrders.length ? (
                  <ul className="recent-orders">
                    {data.recentOrders.map((order) => (
                      <li key={order.id}>
                        <div className="recent-identity">
                          <button className="text-button mono" onClick={() => onOrder(order.id)}>{order.reference}</button>
                          <small>{order.recipientName}</small>
                        </div>
                        <div className="record-badges"><ModeBadge mode={order.mode} /><Badge status={order.status} /></div>
                        <div className="recent-meta">
                          <small>{date(order.createdAt)}</small>
                          <small>Precio aceptado {money(order.acceptedTotal)}</small>
                        </div>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <Empty>No se registraron solicitudes en el período.</Empty>
                )}
              </section>
              <div className="dashboard-side">
                <section className="panel demand-panel">
                  <div className="panel-heading"><h2>Demanda por horario</h2><small>Hora local</small></div>
                  {data.totalOrders ? (
                    <div
                      className="chart"
                      role="img"
                      aria-label={data.demandByHour.map(({ hour, count }) => `${hour}:00, ${count} solicitudes`).join('. ')}
                    >
                      {data.demandByHour.map(({ hour, count }) => (
                        <div className="bar-column" key={hour} title={`${hour}:00 · ${count} solicitudes`}>
                          <div className="bar-track"><div className="bar" style={{ height: `${(count / max) * 100}%` }} /></div>
                          <span>{hour % 4 === 0 ? `${hour}h` : ''}</span>
                        </div>
                      ))}
                    </div>
                  ) : <Empty>Sin demanda registrada en el período.</Empty>}
                </section>
                <section className="panel period-panel">
                  <h2>Resultados operativos</h2>
                  <dl className="period-list">
                    <div><dt>Pedidos recibidos</dt><dd>{data.totalOrders}</dd></div>
                    <div><dt>Pedidos con incidencias</dt><dd className={data.incidents ? 'count-attention' : undefined}>{data.incidents}</dd></div>
                    <div><dt>Solicitudes perdidas</dt><dd>{data.lostRequests}</dd></div>
                    <div>
                      <dt>Entregas dentro de ventana</dt>
                      <dd>{data.delivered ? `${Math.round((data.onTime / data.delivered) * 100)}%` : '—'}</dd>
                    </div>
                  </dl>
                  <small>{data.delivered ? `${data.onTime} de ${data.delivered} entregas evaluadas` : 'Sin entregas para evaluar'}</small>
                </section>
              </div>
            </div>
            <section className="panel finance-summary">
              <h2>Resultados financieros</h2>
              <dl>
                <div><dt>Ingresos registrados</dt><dd>{money(data.income)}</dd></div>
                <div><dt>Costos</dt><dd>{money(data.costs)}</dd></div>
                <div><dt>Reembolsos</dt><dd>{money(data.refunds)}</dd></div>
                <div><dt>Margen operativo</dt><dd>{money(data.margin)}</dd></div>
              </dl>
            </section>
          </>
        )}
      </section>
    </>
  );
}
