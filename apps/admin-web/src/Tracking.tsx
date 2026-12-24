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
import type { Courier, Order } from './types';

interface Device {
  id: string;
  courierId: string;
  courierName: string;
  name: string;
  active: boolean;
  lastCapturedAt: string | null;
  lastReceivedAt: string | null;
  lastValidAt: string | null;
  latitude: number | null;
  longitude: number | null;
  version: number;
}
interface Notice {
  id: string;
  orderId: string;
  reference?: string;
  kind: string;
  message: string;
  occurredAt: string;
  createdAt: string;
  customerRelevant: boolean;
  acknowledged?: boolean;
}
const token = () =>
  Array.from(crypto.getRandomValues(new Uint8Array(32)), (x) => x.toString(16).padStart(2, '0')).join('');
export function TrackingDevices({ revision, refresh, isAdmin }: PageProps) {
  const { data, error, loading } = useData<Device[]>('/tracking/devices', revision);
  const couriers = useData<Courier[]>('/couriers', revision);
  const [create, setCreate] = useState(false);
  const [secret, setSecret] = useState(token);
  const [credential, setCredential] = useState<object>();
  const [revoke, setRevoke] = useState<Device>();
  return (
    <>
      <div className="section-toolbar">
        <p>
          Dispositivos reales vinculados a un repartidor. La app Android todavía no forma parte de esta fase.
        </p>
        {isAdmin && (
          <button
            className="primary"
            onClick={() => {
              setSecret(token());
              setCredential(undefined);
              setCreate(true);
            }}
          >
            Registrar dispositivo
          </button>
        )}
      </div>
      <ErrorBox message={error || couriers.error} />
      <section className="panel">
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table
            headers={['Dispositivo', 'Repartidor', 'Estado', 'Última recepción', 'Ubicación válida', '']}
          >
            {data.map((d) => (
              <tr key={d.id}>
                <td><strong>{d.name}</strong></td>
                <td>{d.courierName}</td>
                <td><span className={`badge${d.active ? ' tone-positive' : ''}`}>{d.active ? 'Activo' : 'Revocado'}</span></td>
                <td>{date(d.lastReceivedAt)}</td>
                <td>
                  {d.latitude === null
                    ? 'Sin datos válidos'
                    : `${d.latitude.toFixed(6)}, ${d.longitude?.toFixed(6)}`}
                  <small>{date(d.lastValidAt)}</small>
                </td>
                <td>
                  {d.active && isAdmin && <button onClick={() => setRevoke(d)}>Revocar dispositivo</button>}
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>Sin dispositivos registrados. No se muestra seguimiento simulado.</Empty>
        )}
      </section>
      {create && (
        <Modal
          title="Registrar dispositivo GPS"
          onClose={() => {
            setCreate(false);
            setCredential(undefined);
            setSecret('');
          }}
        >
          {credential ? (
            <>
              <p>
                Credencial generada. Guárdala en la configuración privada del dispositivo; no se podrá
                consultar el secreto después de cerrar.
              </p>
              <pre style={{ overflowWrap: 'anywhere', whiteSpace: 'pre-wrap' }}>
                {JSON.stringify(credential, null, 2)}
              </pre>
            </>
          ) : (
            <Form
              label="Crear credencial GPS"
              onDone={refresh}
              onSubmit={async (f, key) => {
                const device = await api<Device>(
                  '/tracking/devices',
                  { courierId: val(f, 'courier'), name: val(f, 'name'), token: secret },
                  'POST',
                  key,
                );
                setCredential({ deviceId: device.id, courierId: device.courierId, token: secret });
              }}
            >
              <Field label="Repartidor del dispositivo">
                <select name="courier" required defaultValue="">
                  <option value="">Selecciona un repartidor</option>
                  {couriers.data?.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Nombre del dispositivo">
                <input name="name" required maxLength={160} />
              </Field>
            </Form>
          )}
        </Modal>
      )}
      {revoke && (
        <Modal title="Revocar dispositivo GPS" onClose={() => setRevoke(undefined)}>
          <p>
            {revoke.name} · {revoke.courierName}
          </p>
          <Form
            label="Confirmar revocación del dispositivo"
            onDone={() => {
              setRevoke(undefined);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                `/tracking/devices/${revoke.id}/revoke`,
                { version: revoke.version, reason: val(f, 'reason') },
                'POST',
                key,
              )
            }
          >
            <Field label="Motivo de revocación">
              <input name="reason" required maxLength={1000} />
            </Field>
          </Form>
        </Modal>
      )}
    </>
  );
}
export function Notifications({ revision, refresh }: PageProps) {
  const [unread, setUnread] = useState(true);
  const [page, setPage] = useState(1);
  const { data, error, loading } = useData<{ total: number; items: Notice[] }>(
    `/notifications?unread=${unread}&page=${page}`,
    revision,
  );
  return (
    <section className="panel">
      <div className="section-toolbar">
        <h2>Avisos operativos</h2>
        <label className="check">
          <input
            type="checkbox"
            checked={unread}
            onChange={(e) => {
              setUnread(e.target.checked);
              setPage(1);
            }}
          />
          Solo sin leer
        </label>
      </div>
      <p className="fine">
        Avisos persistidos. Marcar leído afecta únicamente a tu usuario. No se enviaron SMS, correo ni
        notificaciones externas.
      </p>
      <ErrorBox message={error} />
      {loading && !data ? (
        <Loading />
      ) : data?.items.length ? (
        <Table headers={['Detectado', 'Pedido', 'Aviso', 'Relevancia', '']}>
          {data.items.map((n) => (
            <tr key={n.id}>
              <td>{date(n.createdAt)}</td>
              <td><strong className="mono">{n.reference}</strong></td>
              <td>{n.message}</td>
              <td>{n.customerRelevant ? 'Cliente y operación' : 'Operación'}</td>
              <td>
                {n.acknowledged ? (
                  <span className="badge">Leído</span>
                ) : (
                  <Form
                    label="Marcar como leído"
                    onDone={refresh}
                    onSubmit={(_, key) =>
                      api(`/notifications/${n.id}/acknowledge`, { note: 'Leído en panel' }, 'POST', key)
                    }
                  >
                    {null}
                  </Form>
                )}
              </td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>Sin avisos en este filtro.</Empty>
      )}
      <div className="form-footer">
        <button disabled={page === 1} onClick={() => setPage(page - 1)}>
          Anterior
        </button>
        <span>
          Página {page} · {data?.total ?? 0} avisos
        </span>
        <button disabled={!data || page * 50 >= data.total} onClick={() => setPage(page + 1)}>
          Siguiente
        </button>
      </div>
    </section>
  );
}
interface Route {
  id: string;
  target: string;
  coordinates: number[][];
  navigationMinutes: number;
  distanceKm: number;
  estimatedCost: number;
  estimatedMargin: number;
  source: string;
  safetyNotes: string;
  reason: string;
  createdAt: string;
  evaluation: { arrival: string; locationSource: string };
}
interface Evaluation {
  position: { latitude: number; longitude: number; capturedAt: string; stale: boolean } | null;
  capacityKg: number | null;
  orderWeightKg: number;
  exclusive: boolean;
  commitments: {
    id: string;
    reference: string;
    reservationEnd: string;
    deliveryWindowEnd: string;
    weightKg: number;
  }[];
}
export function OrderTracking({
  order,
  revision,
  refresh,
  canOperate,
}: Pick<PageProps, 'revision' | 'refresh' | 'canOperate'> & { order: Order }) {
  const tracking = useData<{
    configured: boolean;
    state: {
      latitude: number | null;
      longitude: number | null;
      lastValidAt: string | null;
      lossRaised: boolean;
    } | null;
    notices: Notice[];
  }>(`/orders/${order.id}/tracking`, revision);
  const routes = useData<Route[]>(`/orders/${order.id}/routes`, revision);
  const evaluation = useData<Evaluation>(`/orders/${order.id}/route-evaluation`, revision);
  const gps = tracking.data?.state;
  const effectiveStatus = order.status === 'Incident' ? (order.beforeIncident ?? order.status) : order.status;
  const target = ['Confirmed', 'ToPickup', 'AtPickup'].includes(effectiveStatus)
    ? 'Pickup'
    : effectiveStatus === 'Returning'
      ? 'Return'
      : 'Delivery';
  return (
    <section className="panel">
      <h2>Seguimiento y rutas</h2>
      <ErrorBox message={tracking.error || routes.error || evaluation.error} />
      {tracking.loading && !tracking.data && <Loading />}
      {tracking.data && (
        <dl className="tracking-facts">
          <div><dt>Dispositivo</dt><dd><span className={`badge${tracking.data.configured ? ' tone-positive' : ''}`}>
            {tracking.data.configured ? 'Configurado' : 'Sin dispositivo GPS activo'}
          </span></dd></div>
          <div><dt>Última ubicación válida</dt><dd>{gps?.lastValidAt ? date(gps.lastValidAt) : 'Sin ubicación válida recibida'}</dd></div>
          {gps?.latitude != null && (
            <div><dt>Coordenadas</dt><dd className="mono">{gps.latitude.toFixed(6)}, {gps.longitude?.toFixed(6)}</dd></div>
          )}
        </dl>
      )}
      {gps?.lossRaised && <p className="alert warning">Se superó el umbral sin ubicación válida.</p>}
      <p className="fine">
        Una detención no identifica su causa. Los desvíos requieren geometría de ruta planificada. Los avisos
        avanzados son relevantes para Urgente/Emergencia; las incidencias relevantes se conservan en todas las
        modalidades.
      </p>
      {evaluation.data && (
        <details>
          <summary>Evaluación de capacidad y compromisos</summary>
          <p>
            Carga del pedido: {evaluation.data.orderWeightKg} kg · Capacidad del vehículo:{' '}
            {evaluation.data.capacityKg ?? 'Sin vehículo'} kg ·{' '}
            {evaluation.data.exclusive
              ? 'Servicio exclusivo'
              : 'Permite compartir con compatibilidad comprobada'}
          </p>
          <p>
            {evaluation.data.position
              ? `Posición ${evaluation.data.position.stale ? 'desactualizada' : 'reciente'}: ${evaluation.data.position.latitude}, ${evaluation.data.position.longitude}`
              : 'Sin posición: requiere verificación manual.'}
          </p>
          <Table headers={['Otro compromiso', 'Reserva hasta', 'Ventana de entrega hasta', 'Peso kg']}>
            {evaluation.data.commitments.map((c) => (
              <tr key={c.id}>
                <td>{c.reference}</td>
                <td>{date(c.reservationEnd)}</td>
                <td>{date(c.deliveryWindowEnd)}</td>
                <td>{c.weightKg}</td>
              </tr>
            ))}
          </Table>
        </details>
      )}
      {canOperate &&
        order.acceptedQuoteId &&
        !['Delivered', 'Returned', 'Cancelled'].includes(order.status) && (
          <details>
            <summary>Planificar o revalorar ruta</summary>
            <Form
              key={`${order.version}-${target}`}
              label="Validar y guardar ruta"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/orders/${order.id}/routes`,
                  {
                    orderVersion: order.version,
                    target,
                    coordinates: JSON.parse(val(f, 'coordinates')),
                    navigationMinutes: num(f, 'minutes'),
                    distanceKm: num(f, 'distance'),
                    estimatedCost: num(f, 'cost'),
                    source: val(f, 'source'),
                    safetyNotes: val(f, 'safety'),
                    reason: val(f, 'reason'),
                    locationConfirmed: check(f, 'location'),
                    sharedCompatible: check(f, 'shared'),
                    acceptNegativeMargin: check(f, 'negative'),
                  },
                  'POST',
                  key,
                )
              }
            >
              <p>Etapa: {{ Pickup: 'Recolección', Delivery: 'Entrega', Return: 'Devolución' }[target]}</p>
              <p className="fine">
                No hay proveedor de navegación/tráfico conectado. Registra una ruta y estimaciones comprobadas
                por el operador. El sistema valida capacidad, exclusividad y ventana sin cambiar precio ni
                condiciones aceptadas.
              </p>
              <Field label="Geometría verificada [longitud,latitud]">
                <textarea name="coordinates" rows={4} required maxLength={24000} />
              </Field>
              <div className="form-grid">
                <Field label="Navegación restante de la etapa (min)">
                  <input name="minutes" type="number" min="1" max="1440" required />
                </Field>
                <Field label="Distancia restante de la etapa (km)">
                  <input name="distance" type="number" min="0.01" max="10000" step="0.01" required />
                </Field>
                <Field label="Costo total estimado del pedido USD">
                  <input name="cost" type="number" min="0" max="1000000" step="0.01" required />
                </Field>
              </div>
              <Field label="Fuente y hora de verificación de navegación">
                <input name="source" required maxLength={180} />
              </Field>
              <Field label="Revisión de seguridad y restricciones">
                <textarea name="safety" required maxLength={1000} />
              </Field>
              <Field label="Motivo de planificación o cambio de ruta">
                <input name="reason" required maxLength={1000} />
              </Field>
              <Check
                name="location"
                label="Verifiqué manualmente la ubicación inicial si no hay GPS reciente"
              />
              <Check name="shared" label="Revisé que los servicios compartidos conservan sus condiciones" />
              <Check name="negative" label="Autorizo esta operación si el margen estimado es negativo" />
            </Form>
          </details>
        )}
      {!!routes.data?.length && (
        <details>
          <summary>Versiones de ruta</summary>
          <Table headers={['Fecha', 'Etapa', 'Km', 'Min', 'Margen estimado', 'Fuente', 'Revisión']}>
            {routes.data.map((r) => (
              <tr key={r.id}>
                <td>{date(r.createdAt)}</td>
                <td>{r.target}</td>
                <td>{r.distanceKm}</td>
                <td>{r.navigationMinutes}</td>
                <td>{money(r.estimatedMargin)}</td>
                <td>{r.source}</td>
                <td>{r.safetyNotes}</td>
              </tr>
            ))}
          </Table>
        </details>
      )}
      {!!tracking.data?.notices.length && (
        <Table headers={['Detectado', 'Aviso']}>
          {tracking.data.notices.map((n) => (
            <tr key={n.id}>
              <td>{date(n.createdAt)}</td>
              <td>{n.message}</td>
            </tr>
          ))}
        </Table>
      )}
    </section>
  );
}
