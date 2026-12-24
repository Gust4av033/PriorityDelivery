import { useState } from 'react';
import { api, date, money } from './api';
import {
  Check,
  Empty,
  ErrorBox,
  Field,
  Form,
  Loading,
  Modal,
  Table,
  check,
  num,
  useData,
  val,
} from './components';
import type { PageProps } from './Management';
import type { Order } from './types';

const kinds: Record<string, string> = {
  Damage: 'Daño',
  Delay: 'Retraso',
  ConnectionLoss: 'Pérdida de conexión',
  Breakdown: 'Avería',
  Cancellation: 'Cancelación',
  Claim: 'Reclamación',
  Return: 'Devolución',
  Other: 'Otra incidencia',
};
const states: Record<string, string> = {
  Open: 'Abierto',
  Investigating: 'En investigación',
  Resolved: 'Resuelto',
};
interface Dossier {
  id: string;
  orderId: string;
  reference: string;
  kind: string;
  status: string;
  description: string;
  cause: string;
  responsible: string;
  resolution: string;
  compensationId: string | null;
  createdAt: string;
  resolvedAt: string | null;
  version: number;
}
interface Detail {
  dossier: Dossier;
  evidence: { evidenceId: string; fileName: string; description: string }[];
  history: { id: string; action: string; note: string; actor: string; createdAt: string }[];
}

export function Incidents(props: PageProps & { order?: Order }) {
  const { order, revision, refresh, canOperate } = props;
  const [status, setStatus] = useState('');
  const [page, setPage] = useState(1);
  const [create, setCreate] = useState(false);
  const [selected, setSelected] = useState<string>();
  const query = new URLSearchParams({ page: String(page) });
  if (order) query.set('orderId', order.id);
  if (status) query.set('status', status);
  const { data, error, loading } = useData<{ total: number; items: Dossier[] }>(`/cases?${query}`, revision);
  return (
    <section className="panel">
      <div className="section-toolbar">
        <h2>Incidencias y reclamaciones</h2>
        {order && canOperate && <button onClick={() => setCreate(true)}>Abrir expediente</button>}
      </div>
      {!order && (
        <p className="fine">
          Abre un expediente desde el detalle de un pedido. Resolverlo conserva el estado operativo del
          servicio; su reanudación se gestiona desde Pedidos.
        </p>
      )}
      <Field label="Estado del expediente">
        <select
          value={status}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(1);
          }}
        >
          <option value="">Todos</option>
          {Object.entries(states).map(([k, label]) => (
            <option key={k} value={k}>
              {label}
            </option>
          ))}
        </select>
      </Field>
      <ErrorBox message={error} />
      {loading && !data ? (
        <Loading />
      ) : data?.items.length ? (
        <Table headers={['Pedido', 'Tipo', 'Descripción', 'Estado', 'Responsable', '']}>
          {data.items.map((x) => (
            <tr key={x.id}>
              <td><strong className="mono">{x.reference}</strong></td>
              <td>{kinds[x.kind]}</td>
              <td>{x.description}</td>
              <td><span className={`badge incident-${x.status}`}>{states[x.status]}</span></td>
              <td>{x.responsible || 'Sin asignar'}</td>
              <td>
                <button onClick={() => setSelected(x.id)}>Ver expediente</button>
              </td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>Sin expedientes en este filtro.</Empty>
      )}
      <div className="form-footer">
        <button disabled={page === 1} onClick={() => setPage(page - 1)}>
          Anterior
        </button>
        <span>
          Página {page} · {data?.total ?? 0} expedientes
        </span>
        <button disabled={!data || page * 50 >= data.total} onClick={() => setPage(page + 1)}>
          Siguiente
        </button>
      </div>
      {create && order && (
        <Modal title="Abrir expediente" onClose={() => setCreate(false)}>
          <Form
            label="Registrar expediente"
            onDone={() => {
              setCreate(false);
              refresh();
            }}
            onSubmit={async (f, key) => {
              const result = await api<Dossier>(
                '/cases',
                {
                  orderId: order.id,
                  orderVersion: order.version,
                  kind: val(f, 'kind'),
                  description: val(f, 'description'),
                  suspendService: check(f, 'suspend'),
                },
                'POST',
                key,
              );
              setSelected(result.id);
            }}
          >
            <Field label="Tipo de incidencia">
              <select name="kind">
                {Object.entries(kinds).map(([k, label]) => (
                  <option key={k} value={k}>
                    {label}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Descripción del caso">
              <textarea name="description" required maxLength={1000} />
            </Field>
            {order.acceptedQuoteId && !['Delivered', 'Returned', 'Cancelled'].includes(order.status) && (
              <Check name="suspend" label="Marcar el servicio en incidencia y conservar su reserva" />
            )}
          </Form>
        </Modal>
      )}
      {selected && !create && (
        <Modal title="Expediente de incidencia" onClose={() => setSelected(undefined)}>
          <CaseDetail id={selected} {...props} />
        </Modal>
      )}
    </section>
  );
}
function CaseDetail({ id, revision, refresh, canOperate, isAdmin }: PageProps & { id: string }) {
  const { data, error } = useData<Detail>(`/cases/${id}`, revision);
  if (!data)
    return (
      <>
        <ErrorBox message={error} />
        <Loading />
      </>
    );
  const x = data.dossier;
  return (
    <>
      <ErrorBox message={error} />
      <p>
        <strong>
          {x.reference} · {kinds[x.kind]}
        </strong>
      </p>
      <p>{x.description}</p>
      <p>
        {states[x.status]} · {date(x.createdAt)}
      </p>
      {x.status !== 'Resolved' && canOperate ? (
        <Form
          key={x.version}
          label="Guardar seguimiento"
          onDone={refresh}
          onSubmit={(f, key) =>
            api(
              `/cases/${id}`,
              {
                version: x.version,
                status: val(f, 'status'),
                cause: val(f, 'cause'),
                responsible: val(f, 'responsible'),
                resolution: val(f, 'resolution'),
                note: val(f, 'note'),
              },
              'PUT',
              key,
            )
          }
        >
          <Field label="Nuevo estado del expediente">
            <select name="status" defaultValue={x.status}>
              {Object.entries(states)
                .filter(([k]) => x.status === 'Open' || k !== 'Open')
                .map(([k, label]) => (
                  <option key={k} value={k}>
                    {label}
                  </option>
                ))}
            </select>
          </Field>
          <Field label="Causa o resultado de investigación">
            <textarea name="cause" defaultValue={x.cause} maxLength={1000} />
          </Field>
          <Field label="Responsable de resolución">
            <input name="responsible" defaultValue={x.responsible} maxLength={1000} />
          </Field>
          <Field label="Resolución">
            <textarea name="resolution" defaultValue={x.resolution} maxLength={1000} />
          </Field>
          <Field label="Nota de seguimiento">
            <textarea name="note" required maxLength={1000} />
          </Field>
        </Form>
      ) : (
        <dl>
          <dt>Causa</dt>
          <dd>{x.cause || 'Pendiente'}</dd>
          <dt>Responsable</dt>
          <dd>{x.responsible || 'Pendiente'}</dd>
          <dt>Resolución</dt>
          <dd>{x.resolution || 'Pendiente'}</dd>
        </dl>
      )}
      <h3>Evidencias vinculadas</h3>
      {data.evidence.length ? (
        <ul>
          {data.evidence.map((e) => (
            <li key={e.evidenceId}>
              <a href={`/api/orders/${x.orderId}/evidence/${e.evidenceId}/download`}>{e.fileName}</a> ·{' '}
              {e.description}
            </li>
          ))}
        </ul>
      ) : (
        <p className="muted">Sin evidencias vinculadas.</p>
      )}
      {canOperate && x.status !== 'Resolved' && (
        <EvidenceLink dossier={x} revision={revision} refresh={refresh} />
      )}
      {x.compensationId ? (
        <p>
          Compensación registrada en Finanzas: <span className="mono">{x.compensationId}</span>
        </p>
      ) : (
        isAdmin &&
        x.status === 'Resolved' && (
          <details>
            <summary>Registrar compensación</summary>
            <p className="fine">
              Registra únicamente un pago efectivamente realizado. Se añadirá un reembolso al libro
              financiero.
            </p>
            <Form
              label="Registrar compensación pagada"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/cases/${id}/compensation`,
                  { version: x.version, amount: num(f, 'amount'), reason: val(f, 'reason') },
                  'POST',
                  key,
                )
              }
            >
              <Field label="Compensación USD">
                <input name="amount" type="number" step="0.01" min="0.01" max="1000000" required />
              </Field>
              <Field label="Motivo y comprobante">
                <input name="reason" required maxLength={1000} />
              </Field>
            </Form>
          </details>
        )
      )}
      <h3>Historial</h3>
      <Table headers={['Fecha', 'Actor', 'Nota']}>
        {data.history.map((e) => (
          <tr key={e.id}>
            <td>{date(e.createdAt)}</td>
            <td>{e.actor}</td>
            <td>{e.note}</td>
          </tr>
        ))}
      </Table>
    </>
  );
}
function EvidenceLink({
  dossier: x,
  revision,
  refresh,
}: {
  dossier: Dossier;
  revision: number;
  refresh: () => void;
}) {
  const { data, error } = useData<{ evidence: { id: string; fileName: string }[] }>(
    `/orders/${x.orderId}/custody`,
    revision,
  );
  return (
    <>
      <ErrorBox message={error} />
      <p className="fine">Los archivos se cargan en Custodia del pedido.</p>
      <Form
        label="Vincular evidencia"
        onDone={refresh}
        onSubmit={(f, key) =>
          api(`/cases/${x.id}/evidence`, { version: x.version, evidenceId: val(f, 'evidence') }, 'POST', key)
        }
      >
        <Field label="Evidencia del pedido">
          <select name="evidence" required defaultValue="">
            <option value="">Selecciona un archivo</option>
            {data?.evidence.map((e) => (
              <option key={e.id} value={e.id}>
                {e.fileName}
              </option>
            ))}
          </select>
        </Field>
      </Form>
    </>
  );
}

export function OrderMeasurements({
  order,
  revision,
  refresh,
  canOperate,
}: Pick<PageProps, 'revision' | 'refresh' | 'canOperate'> & { order: Order }) {
  const { data, error } = useData<
    { id: string; distanceKm: number; operatingMinutes: number; basis: string; createdAt: string }[]
  >(`/orders/${order.id}/measurements`, revision);
  const latest = data?.[0];
  return (
    <section className="panel">
      <h2>Tiempo y distancia atribuibles</h2>
      <ErrorBox message={error} />
      <p className="fine">
        Mediciones finales declaradas por el operador. En rutas compartidas, documenta el reparto de
        kilómetros y minutos para evitar contarlos en varios pedidos.
      </p>
      {latest && (
        <p>
          {latest.distanceKm} km · {latest.operatingMinutes} min · {latest.basis}
        </p>
      )}
      {canOperate && ['Delivered', 'Returned', 'Cancelled'].includes(order.status) && data && (
        <Form
          key={latest?.id ?? 'new'}
          label={latest ? 'Guardar corrección de medición' : 'Guardar medición'}
          onDone={refresh}
          onSubmit={(f, key) =>
            api(
              `/orders/${order.id}/measurements`,
              {
                supersedesId: latest?.id ?? null,
                distanceKm: num(f, 'km'),
                operatingMinutes: num(f, 'minutes'),
                basis: val(f, 'basis'),
              },
              'POST',
              key,
            )
          }
        >
          <div className="form-grid">
            <Field label="Kilómetros atribuibles">
              <input
                name="km"
                type="number"
                min="0"
                max="100000"
                step="0.01"
                defaultValue={latest?.distanceKm}
                required
              />
            </Field>
            <Field label="Minutos de operación atribuibles">
              <input
                name="minutes"
                type="number"
                min="0.01"
                max="525600"
                step="0.01"
                defaultValue={latest?.operatingMinutes}
                required
              />
            </Field>
          </div>
          <Field label="Fuente de medición y criterio de reparto">
            <input name="basis" required maxLength={1000} />
          </Field>
        </Form>
      )}
      {!!data?.length && (
        <details>
          <summary>Versiones de medición</summary>
          <Table headers={['Fecha', 'Km', 'Minutos', 'Fuente']}>
            {data.map((m) => (
              <tr key={m.id}>
                <td>{date(m.createdAt)}</td>
                <td>{m.distanceKm}</td>
                <td>{m.operatingMinutes}</td>
                <td>{m.basis}</td>
              </tr>
            ))}
          </Table>
        </details>
      )}
    </section>
  );
}

export function Profitability({ range, revision }: { range: string; revision: number }) {
  const { data, error, loading } = useData<
    {
      id: string;
      reference: string;
      income: number;
      costs: number;
      refunds: number;
      margin: number;
      distanceKm: number | null;
      operatingMinutes: number | null;
      marginPerKm: number | null;
      marginPerHour: number | null;
    }[]
  >(`/reports/profitability?${range}`, revision);
  return (
    <section className="panel">
      <div className="section-toolbar">
        <h2>Rentabilidad por pedido</h2>
        <a className="button" href={`/api/reports/profitability.csv?${range}`}>
          Exportar rentabilidad CSV
        </a>
      </div>
      <p className="fine">
        Pedidos creados en el intervalo seleccionado; movimientos asociados de toda su vida. Excluye gastos
        generales sin pedido. USD/h y USD/km usan mediciones declaradas, nunca kilómetros cotizados. Un guion
        indica falta de medición.
      </p>
      <ErrorBox message={error} />
      {loading && !data ? (
        <Loading />
      ) : data?.length ? (
        <Table
          headers={[
            'Pedido',
            'Ingresos',
            'Costos',
            'Reembolsos',
            'Margen',
            'Km',
            'Minutos',
            'USD/km',
            'USD/h',
          ]}
        >
          {data.map((x) => (
            <tr key={x.id}>
              <td>{x.reference}</td>
              <td>{money(x.income)}</td>
              <td>{money(x.costs)}</td>
              <td>{money(x.refunds)}</td>
              <td>{money(x.margin)}</td>
              <td>{x.distanceKm ?? '—'}</td>
              <td>{x.operatingMinutes ?? '—'}</td>
              <td>{x.marginPerKm === null ? '—' : money(x.marginPerKm)}</td>
              <td>{x.marginPerHour === null ? '—' : money(x.marginPerHour)}</td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty />
      )}
    </section>
  );
}
