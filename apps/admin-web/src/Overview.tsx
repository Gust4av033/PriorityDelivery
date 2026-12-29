import { useState } from 'react';
import { date, localInput, money } from './api';
import { Badge, Empty, ErrorBox, Field, Loading, ModeBadge, Table, useData } from './components';
import type { Dashboard, Status } from './types';

const periods = [[30, 'Últimos 30 días'], [1, 'Hoy'], [7, 'Últimos 7 días']] as const;
const dayMs = 86_400_000;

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
  const [period, setPeriod] = useState<number | null>(30);
  const range = new URLSearchParams();
  if (from) range.set('from', new Date(`${from}T00:00:00-06:00`).toISOString());
  if (to) range.set('to', new Date(Date.parse(`${to}T00:00:00-06:00`) + dayMs).toISOString());
  const query = range.size ? `?${range}` : '';
  const { data, error, loading } = useData<Dashboard>(`/dashboard${query}`, revision);
  const peak = data?.demandByHour.reduce<{ hour: number; count: number } | undefined>(
    (highest, hour) => !highest || hour.count > highest.count ? hour : highest, undefined,
  );
  const onTime = data?.delivered ? Math.round((data.onTime / data.delivered) * 100) : null;

  function selectPeriod(days: number) {
    const now = Date.now();
    setPeriod(days);
    setFrom(days === 30 ? '' : localInput(new Date(now - (days - 1) * dayMs).toISOString()).slice(0, 10));
    setTo(days === 30 ? '' : localInput(new Date(now).toISOString()).slice(0, 10));
  }

  return (
    <>
      <div className="section-toolbar report-toolbar">
        <div className="chip-group" role="group" aria-label="Período del resumen">
          {periods.map(([days, label]) => (
            <button type="button" key={days} aria-pressed={period === days} onClick={() => selectPeriod(days)}>
              {label}
            </button>
          ))}
        </div>
        <div className="filters report-filters">
          <Field label="Desde">
            <input aria-label="Dashboard desde" type="date" value={from} onChange={(e) => {
              setFrom(e.target.value);
              setPeriod(null);
            }} />
          </Field>
          <Field label="Hasta">
            <input aria-label="Dashboard hasta" type="date" value={to} onChange={(e) => {
              setTo(e.target.value);
              setPeriod(null);
            }} />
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
          <div className="dashboard-metrics">
            <section className="panel dashboard-metric">
              <h2>Ingresos registrados <span aria-hidden="true">$</span></h2>
              <strong>{money(data.income)}</strong>
              <small>Cobros registrados en el período</small>
            </section>
            <section className="panel dashboard-metric">
              <h2>Margen operativo <span aria-hidden="true">≡</span></h2>
              <strong>{money(data.margin)}</strong>
              <small>{money(data.costs)} costos · {money(data.refunds)} reembolsos</small>
            </section>
            <section className="panel dashboard-metric">
              <h2>Pedidos recibidos <span aria-hidden="true">▣</span></h2>
              <strong>{data.totalOrders}</strong>
              <small>{data.activeOrders} servicios activos en total</small>
            </section>
            <section className="panel dashboard-metric">
              <h2>Cumplimiento de entrega <span aria-hidden="true">◷</span></h2>
              <strong>{onTime === null ? '—' : `${onTime}%`}</strong>
              {onTime !== null && <progress aria-label="Cumplimiento de entrega" value={onTime} max={100} />}
              <small>{data.delivered ? `${data.onTime} de ${data.delivered} dentro de ventana` : 'Sin entregas para evaluar'}</small>
            </section>
          </div>
          <div className="dashboard-grid">
            <section className="panel demand-panel">
              <div className="panel-heading">
                <h2>Demanda por horario</h2>
                {peak && peak.count > 0 && <span className="badge mode-Express">Pico {peak.hour}:00 ({peak.count})</span>}
              </div>
              {peak && peak.count > 0 ? (
                <div className="chart" role="img"
                  aria-label={`Hora de El Salvador. ${data.demandByHour.map(({ hour, count }) => `${hour}:00, ${count} solicitudes`).join('. ')}`}>
                  {data.demandByHour.map(({ hour, count }) => (
                    <div className="bar-column" key={hour} title={`${hour}:00 · ${count} solicitudes`}>
                      <div className="bar-track">
                        <div className={count === peak.count ? 'bar peak' : 'bar'} style={{ height: `${(count / peak.count) * 100}%` }} />
                      </div>
                      <span>{hour % 4 === 0 ? `${hour}h` : ''}</span>
                    </div>
                  ))}
                </div>
              ) : <Empty>Sin demanda registrada en el período.</Empty>}
            </section>
            <section className="panel period-panel">
              <h2>Pulso de la operación</h2>
              <dl className="period-list">
                <div><dt><button className="text-button" onClick={onAvailability}>Repartidores disponibles</button></dt><dd>{data.availableCouriers}</dd></div>
                <div><dt>Pedidos con incidencias</dt><dd>{data.incidents}</dd></div>
                <div><dt>Solicitudes perdidas</dt><dd>{data.lostRequests}</dd></div>
              </dl>
              <button className="text-button" onClick={() => onOrders('PendingConfirmation')}>Revisar confirmaciones <span aria-hidden="true">↗</span></button>
            </section>
          </div>
          <section className="panel recent-panel">
            <div className="panel-heading">
              <h2>Solicitudes recientes</h2>
              <button className="text-button" onClick={() => onOrders()}>Ver listado completo <span aria-hidden="true">→</span></button>
            </div>
            {data.recentOrders.length ? (
              <Table label="Solicitudes recientes" headers={['Pedido', 'Cliente / destinatario', 'Modalidad', 'Estado', 'Total aceptado']}>
                {data.recentOrders.map((order) => (
                  <tr key={order.id}>
                    <td>
                      <button className="text-button mono" onClick={() => onOrder(order.id)}>{order.reference}</button>
                      <small>{date(order.createdAt)}</small>
                    </td>
                    <td><strong>{order.customerName ?? '—'}</strong><small>{order.recipientName}</small></td>
                    <td><ModeBadge mode={order.mode} /></td>
                    <td><Badge status={order.status} /></td>
                    <td className="amount">{money(order.acceptedTotal)}</td>
                  </tr>
                ))}
              </Table>
            ) : <Empty>No se registraron solicitudes en el período.</Empty>}
          </section>
        </>
      )}
    </>
  );
}
