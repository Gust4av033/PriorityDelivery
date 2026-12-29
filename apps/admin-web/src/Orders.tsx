import { useEffect, useState } from 'react';
import { CustomerDirectory, type CustomerDetails } from './CustomerDirectory';
import { Custody } from './Custody';
import { Incidents, OrderMeasurements } from './Incidents';
import { OrderLegal } from './Legal';
import { OrderTracking } from './Tracking';
import { PriceBreakdown } from './PriceBreakdown';
import { api, date, localInput, money, utc } from './api';
import {
  Badge,
  Check,
  Empty,
  ErrorBox,
  Field,
  Form,
  Loading,
  Modal,
  ModeBadge,
  Table,
  check,
  num,
  useData,
  val,
} from './components';
import { type PageProps } from './Management';
import {
  modes,
  statuses,
  type Courier,
  type Customer,
  type Detail,
  type Mode,
  type Order,
  type Status,
  type Tariff,
} from './types';

const modePriority: Record<Mode, number> = { Standard: 0, Express: 1, Urgent: 2, Emergency: 3 };
const quickStatuses = ['InTransit', 'PendingConfirmation', 'Incident', 'Delivered'] as const;

export function Orders(props: PageProps & {
  initialStatus?: Status;
  initialOrderId?: string;
  onOrderOpened?: () => void;
}) {
  const { revision, refresh, canOperate } = props;
  const [q, setQ] = useState('');
  const [status, setStatus] = useState<string>(props.initialStatus ?? '');
  const [mode, setMode] = useState('');
  const [sort, setSort] = useState('recent');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<string>();
  const [create, setCreate] = useState(false);
  useEffect(() => {
    if (props.initialOrderId) {
      setSelected(props.initialOrderId);
      props.onOrderOpened?.();
    }
  }, [props.initialOrderId]);
  const query = new URLSearchParams({ q, page: String(page) });
  if (status) query.set('status', status);
  const { data, error, loading } = useData<{ items: Order[]; total: number; pageSize: number }>(
    `/orders?${query}`,
    revision,
  );
  const orders = data?.items.filter((order) => !mode || order.mode === mode) ?? [];
  if (sort === 'priority') orders.sort((a, b) => modePriority[b.mode] - modePriority[a.mode]);
  if (sort === 'oldest') orders.reverse();
  function filterByStatus(value: string) {
    setStatus(value);
    setPage(1);
  }

  function focusOrderSurface() {
    window.requestAnimationFrame(() => {
      document.getElementById('order-surface')?.focus({ preventScroll: true });
      window.scrollTo(0, 0);
    });
  }
  function openOrder(id: string) {
    setSelected(id);
    focusOrderSurface();
  }
  if (selected) {
    return (
      <OrderDetail
        key={selected}
        id={selected}
        onBack={() => {
          setSelected(undefined);
          focusOrderSurface();
        }}
        {...props}
      />
    );
  }
  return (
    <div id="order-surface" tabIndex={-1}>
      <div className="section-toolbar order-toolbar">
        <div className="filters">
          <Field label="Buscar pedidos">
            <input
              className="search"
              type="search"
              placeholder="Referencia, cliente o destinatario"
              value={q}
              onChange={(e) => {
                setQ(e.target.value);
                setPage(1);
              }}
            />
          </Field>
          <Field label="Estado">
            <select
              aria-label="Filtrar por estado"
              value={status}
              onChange={(e) => filterByStatus(e.target.value)}
            >
              <option value="">Todos los estados</option>
              {Object.entries(statuses).map(([value, label]) => (
                <option value={value} key={value}>{label}</option>
              ))}
            </select>
          </Field>
        </div>
        {canOperate && (
          <button className="primary" onClick={() => setCreate(true)}>
            + Nueva solicitud
          </button>
        )}
      </div>
      <ErrorBox message={error} />
      <div className="chip-group" role="group" aria-label="Filtros rápidos de pedidos">
        <button type="button" aria-pressed={!status} onClick={() => filterByStatus('')}>Todos</button>
        {quickStatuses.map((value) => (
          <button type="button" key={value} aria-pressed={status === value} onClick={() => filterByStatus(value)}>
            {statuses[value]}
          </button>
        ))}
      </div>
      {data && (
        <dl className="order-metrics" aria-label="Resumen de pedidos">
          <div><dt>Resultados</dt><dd>{data.total}</dd></div>
          <div><dt>Urgentes / Emergencia en vista</dt><dd>{orders.filter((o) => o.mode === 'Urgent' || o.mode === 'Emergency').length}</dd></div>
          <div><dt>En incidencia en vista</dt><dd>{orders.filter((o) => o.status === 'Incident').length}</dd></div>
          <div><dt>Con precio aceptado en vista</dt><dd>{orders.filter((o) => o.acceptedQuoteId).length}</dd></div>
        </dl>
      )}
      <section className="panel order-list" aria-labelledby="order-list-title">
        <div className="panel-heading order-list-head">
          <div>
            <h2 id="order-list-title">Listado de pedidos</h2>
            {data && <small>{data.total} resultados de búsqueda</small>}
          </div>
          <div className="filters order-view-filters">
            <Field label="Modalidad en esta página">
              <select value={mode} onChange={(e) => setMode(e.target.value)}>
                <option value="">Todas las modalidades</option>
                {Object.entries(modes).map(([value, label]) => (
                  <option value={value} key={value}>{label}</option>
                ))}
              </select>
            </Field>
            <Field label="Orden en esta página">
              <select value={sort} onChange={(e) => setSort(e.target.value)}>
                <option value="recent">Más recientes</option>
                <option value="oldest">Más antiguos</option>
                <option value="priority">Mayor prioridad</option>
              </select>
            </Field>
          </div>
        </div>
        {loading && !data ? (
          <Loading />
        ) : orders.length ? (
          <Table
            label="Pedidos"
            headers={[
              'Pedido',
              'Cliente / destinatario',
               'Modalidad',
               'Estado',
               'Repartidor',
               'Total aceptado',
              'Recibido',
            ]}
          >
            {orders.map((o) => (
              <tr key={o.id} className={`order-row-${o.mode}`}>
                <td className="mono">
                  <button className="text-button" onClick={() => openOrder(o.id)}>
                    {o.reference} <span aria-hidden="true">↗</span>
                  </button>
                </td>
                <td>
                  <strong>{o.customerName}</strong>
                  <small>{o.recipientName}</small>
                </td>
                <td>
                  <ModeBadge mode={o.mode} />
                </td>
                <td>
                  <Badge status={o.status} />
                </td>
                <td>{o.courierName ?? 'Sin asignar'}</td>
                <td className="amount">{money(o.acceptedTotal)}</td>
                <td>
                  <time dateTime={o.createdAt}>{date(o.createdAt)}</time>
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          !error && (
            <Empty>
              {data?.items.length && mode
                ? 'No hay pedidos de esta modalidad en la página actual.'
                : 'No hay pedidos que coincidan con esta consulta.'}
            </Empty>
          )
        )}
        <div className="pagination">
          <span>
            Página {page}{data && ` de ${Math.max(1, Math.ceil(data.total / data.pageSize))}`}
            {data && mode && ` · ${orders.length} de ${data.items.length} visibles`}
          </span>
          <div>
            <button disabled={page === 1} onClick={() => setPage((x) => Math.max(1, x - 1))}>
              Anterior
            </button>
            <button disabled={!data || page * data.pageSize >= data.total} onClick={() => setPage((x) => x + 1)}>
              Siguiente
            </button>
          </div>
        </div>
      </section>
      {create && (
        <Modal title="Nueva solicitud" onClose={() => setCreate(false)}>
          <OrderForm
            refresh={refresh}
            revision={revision}
            onDone={(id) => {
              setCreate(false);
              refresh();
              openOrder(id);
            }}
          />
        </Modal>
      )}
    </div>
  );
}
function OrderForm({
  order,
  revision,
  refresh,
  onDone,
}: {
  order?: Order;
  revision: number;
  refresh: () => void;
  onDone: (id: string) => void;
}) {
  const [customerSearch, setCustomerSearch] = useState('');
  const customers = useData<Customer[]>(
    `/customers${customerSearch ? `?q=${encodeURIComponent(customerSearch)}` : ''}`,
    revision,
  );
  const [customer, setCustomer] = useState(
    order ? { id: order.customerId, name: order.customerName ?? 'Cliente del pedido' } : null,
  );
  const [directoryOpen, setDirectoryOpen] = useState(false);
  const directory = useData<CustomerDetails>(customer ? `/customers/${customer.id}/details` : null, revision);
  const [groups, setGroups] = useState(() => ({
    recipient: {
      source: '',
      manual: !!order,
      values: [order?.recipientName ?? '', order?.recipientPhone ?? ''],
    },
    pickup: {
      source: '',
      manual: !!order,
      values: [order?.pickupAddress ?? '', String(order?.pickupLat ?? ''), String(order?.pickupLng ?? '')],
    },
    delivery: {
      source: '',
      manual: !!order,
      values: [
        order?.deliveryAddress ?? '',
        String(order?.deliveryLat ?? ''),
        String(order?.deliveryLng ?? ''),
      ],
    },
  }));
  type Group = keyof typeof groups;
  const contacts = directory.data?.contacts.filter((entry) => entry.active) ?? [];
  const addresses = directory.data?.addresses.filter((entry) => entry.active) ?? [];
  const addressValues = (entry: CustomerDetails['addresses'][number]) => [
    entry.address,
    String(entry.latitude),
    String(entry.longitude),
  ];

  useEffect(() => {
    if (!customer || !directory.data) return;
    const eligible = directory.data.contacts.filter((entry) => entry.active && entry.role === 'Recipient');
    const locations = directory.data.addresses.filter((entry) => entry.active);
    const pickup = locations.find((entry) => entry.id === directory.data?.defaultPickupAddressId);
    const delivery = locations.find((entry) => entry.id === directory.data?.defaultDeliveryAddressId);
    const suggestions = {
      pickup: pickup ?? (locations.length === 1 && !delivery ? locations[0] : undefined),
      delivery,
    };
    setGroups((current) => {
      const next = { ...current };
      const contact = eligible.length === 1 ? eligible[0] : undefined;
      if (contact && !current.recipient.manual && !current.recipient.source) {
        next.recipient = { source: contact.id, manual: false, values: [contact.name, contact.phone] };
      }
      for (const route of ['pickup', 'delivery'] as const) {
        const location = suggestions[route];
        if (location && !current[route].manual && !current[route].source) {
          next[route] = { source: location.id, manual: false, values: addressValues(location) };
        }
      }
      return next;
    });
  }, [customer, directory.data]);

  function changeCustomer(id: string) {
    if (id === customer?.id) return;
    setCustomer(customers.data?.find((entry) => entry.id === id) ?? null);
    setGroups((current) => {
      const next = { ...current };
      for (const group of ['recipient', 'pickup', 'delivery'] as const) {
        if (current[group].source) {
          next[group] = { ...current[group], source: '', values: current[group].values.map(() => '') };
        }
      }
      return next;
    });
  }

  function choose(group: Group, id: string, values?: string[]) {
    if (!values) {
      setGroups((current) => ({ ...current, [group]: { ...current[group], source: '', manual: true } }));
      return;
    }
    if (
      groups[group].manual &&
      groups[group].values.some(Boolean) &&
      !window.confirm('Se reemplazarán los datos de este bloque en la solicitud. ¿Usar los datos guardados?')
    )
      return;
    setGroups((current) => ({ ...current, [group]: { source: id, manual: false, values } }));
  }

  function editValue(group: Group, index: number, value: string) {
    setGroups((current) => {
      const previous = current[group];
      // A manually replaced address must not inherit coordinates from the directory entry.
      const replacingSavedAddress = group !== 'recipient' && index === 0 && !!previous.source;
      const values = replacingSavedAddress
        ? [value, '', '']
        : previous.values.map((entry, position) => (position === index ? value : entry));
      return { ...current, [group]: { source: '', manual: true, values } };
    });
  }

  const [mode, setMode] = useState<Mode>(order?.mode ?? 'Standard');
  return (
    <>
      <ErrorBox message={customers.error} />
      <ErrorBox message={directory.error} />
      <Form
        retrySameData
        label={order ? 'Guardar solicitud' : 'Crear solicitud'}
        onSubmit={async (f, key) => {
          const result = await api<Order>(
            `/orders${order ? `/${order.id}` : ''}`,
            {
              customerId: val(f, 'customerId'),
              recipientName: val(f, 'recipientName'),
              recipientPhone: val(f, 'recipientPhone'),
              pickupAddress: val(f, 'pickupAddress'),
              deliveryAddress: val(f, 'deliveryAddress'),
              pickupLat: num(f, 'pickupLat'),
              pickupLng: num(f, 'pickupLng'),
              deliveryLat: num(f, 'deliveryLat'),
              deliveryLng: num(f, 'deliveryLng'),
              mode: val(f, 'mode'),
              version: order?.version ?? 0,
              cargo: {
                description: val(f, 'description'),
                size: val(f, 'size'),
                weightKg: num(f, 'weightKg'),
                lengthCm: num(f, 'lengthCm'),
                widthCm: num(f, 'widthCm'),
                heightCm: num(f, 'heightCm'),
                declaredValue: num(f, 'declaredValue'),
                exteriorCondition: val(f, 'exteriorCondition'),
                seal: val(f, 'seal') || null,
              },
            },
            order ? 'PUT' : 'POST',
            key,
          );
          onDone(result.id);
        }}
      >
        <h3>Cliente y destinatario</h3>
        <p className="fine">
          Al cambiar el cliente se reemplazan los bloques precargados. Los bloques editados se conservan para
          que los revises.
        </p>
        <div className="form-grid">
          <Field label="Buscar cliente por nombre o teléfono">
            <input type="search" value={customerSearch} onChange={(e) => setCustomerSearch(e.target.value)} />
          </Field>
          <Field label="Cliente remitente">
            <select
              name="customerId"
              required
              value={customer?.id ?? ''}
              onChange={(e) => changeCustomer(e.target.value)}
            >
              <option value="">Seleccionar cliente…</option>
              {customer && !customers.data?.some((entry) => entry.active && entry.id === customer.id) && (
                <option value={customer.id}>{customer.name}</option>
              )}
              {customers.data
                ?.filter((entry) => entry.active)
                .map((entry) => (
                  <option value={entry.id} key={entry.id}>
                    {entry.name}
                  </option>
                ))}
            </select>
          </Field>
        </div>
        {directory.loading && <Loading />}
        {customer && !order && (
          <button type="button" onClick={() => setDirectoryOpen(true)}>
            Gestionar contactos y direcciones
          </button>
        )}
        {customer && (
          <Field
            label="Contacto guardado"
            hint={groups.recipient.source ? 'Datos tomados de la ficha del cliente.' : undefined}
          >
            <select
              value={groups.recipient.source}
              onChange={(e) => {
                const contact = contacts.find((entry) => entry.id === e.target.value);
                choose('recipient', e.target.value, contact && [contact.name, contact.phone]);
              }}
            >
              <option value="">Introducir o conservar datos manuales</option>
              {contacts.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name} · {entry.phone} · {entry.role}
                </option>
              ))}
            </select>
          </Field>
        )}
        <div className="form-grid">
          <Field label="Nombre del destinatario">
            <input
              name="recipientName"
              maxLength={160}
              required
              value={groups.recipient.values[0]}
              onChange={(e) => editValue('recipient', 0, e.target.value)}
            />
          </Field>
          <Field label="Teléfono del destinatario">
            <input
              name="recipientPhone"
              type="tel"
              maxLength={40}
              required
              value={groups.recipient.values[1]}
              onChange={(e) => editValue('recipient', 1, e.target.value)}
            />
          </Field>
        </div>
        <h3>Recolección y entrega</h3>
        {(['pickup', 'delivery'] as const).map((route) => {
          const title = route === 'pickup' ? 'Recolección' : 'Entrega';
          return (
            <div key={route} className="order-stop">
              {customer && (
                <Field
                  label={route === 'pickup' ? 'Recolección guardada' : 'Entrega guardada'}
                  hint={
                    groups[route].source
                      ? 'Dirección y coordenadas tomadas de la ficha del cliente.'
                      : undefined
                  }
                >
                  <select
                    value={groups[route].source}
                    onChange={(e) => {
                      const address = addresses.find((entry) => entry.id === e.target.value);
                      choose(route, e.target.value, address && addressValues(address));
                    }}
                  >
                    <option value="">Introducir o conservar dirección manual</option>
                    {addresses.map((entry) => (
                      <option key={entry.id} value={entry.id}>
                        {entry.label} · {entry.address}
                      </option>
                    ))}
                  </select>
                </Field>
              )}
              <Field
                label={`Dirección de ${title.toLowerCase()}`}
                hint={
                  groups[route].manual
                    ? 'Verifica que las coordenadas correspondan a esta dirección.'
                    : undefined
                }
              >
                <input
                  name={`${route}Address`}
                  maxLength={1000}
                  required
                  value={groups[route].values[0]}
                  onChange={(e) => editValue(route, 0, e.target.value)}
                />
              </Field>
              <div className="form-grid">
                {(['Lat', 'Lng'] as const).map((axis, index) => {
                  const limit = axis === 'Lat' ? 90 : 180;
                  return (
                    <Field
                      key={axis}
                      label={`${axis === 'Lat' ? 'Latitud' : 'Longitud'} ${title.toLowerCase()}`}
                    >
                      <input
                        name={`${route}${axis}`}
                        type="number"
                        step="any"
                        min={-limit}
                        max={limit}
                        required
                        value={groups[route].values[index + 1]}
                        onChange={(e) => editValue(route, index + 1, e.target.value)}
                      />
                    </Field>
                  );
                })}
              </div>
            </div>
          );
        })}
        <h3>Mercancía y modalidad</h3>
        <Field label="Modalidad">
          <select name="mode" value={mode} onChange={(e) => setMode(e.target.value as Mode)}>
            {Object.entries(modes).map(([value, label]) => (
              <option value={value} key={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
        <Field label="Contenido">
          <input name="description" required maxLength={1000} defaultValue={order?.cargo.description} />
        </Field>
        <div className="form-grid">
          <Field label="Tamaño">
            <select name="size" defaultValue={order?.cargo.size ?? 'Small'}>
              <option value="Small">Pequeño</option>
              <option value="Medium">Mediano</option>
              <option value="Large">Grande</option>
            </select>
          </Field>
          {[
            ['weightKg', 'Peso (kg)'],
            ['lengthCm', 'Largo (cm)'],
            ['widthCm', 'Ancho (cm)'],
            ['heightCm', 'Alto (cm)'],
            ['declaredValue', 'Valor declarado USD'],
          ].map(([name, label]) => (
            <Field key={name} label={label}>
              <input
                name={name}
                type="number"
                step="0.01"
                min={name === 'declaredValue' ? '0' : '0.01'}
                required
                defaultValue={order?.cargo[name as 'weightKg']}
              />
            </Field>
          ))}
          <Field label="Estado exterior">
            <input
              name="exteriorCondition"
              required
              maxLength={1000}
              defaultValue={order?.cargo.exteriorCondition}
            />
          </Field>
          <Field label="Precinto (opcional)">
            <input name="seal" defaultValue={order?.cargo.seal ?? ''} />
          </Field>
        </div>
        <div className="order-stop">
          <h3>Resumen de la solicitud</h3>
          <p>
            {customer?.name ?? 'Cliente pendiente'} · {modes[mode]}
          </p>
          <p>
            {groups.pickup.values[0] || 'Recolección pendiente'} →{' '}
            {groups.delivery.values[0] || 'Entrega pendiente'}
          </p>
        </div>
        <p className="fine">
          La solicitud no reserva capacidad. Peso, dimensiones y valor están sujetos a límites provisionales.
        </p>
      </Form>
      {directoryOpen && customer && (
        <Modal title="Contactos y direcciones del cliente" onClose={() => setDirectoryOpen(false)}>
          <CustomerDirectory customer={customer} revision={revision} refresh={refresh} canOperate />
        </Modal>
      )}
    </>
  );
}
const nextStates: Partial<Record<Status, Status[]>> = {
  Requested: ['Cancelled'],
  Quoted: ['PendingConfirmation', 'Cancelled'],
  PendingConfirmation: ['Scheduled', 'Cancelled'],
  Scheduled: ['Cancelled'],
  Confirmed: ['ToPickup', 'Incident', 'Cancelled'],
  ToPickup: ['AtPickup', 'Incident', 'Cancelled'],
  AtPickup: ['Collected', 'Incident', 'Cancelled'],
  Collected: ['InTransit', 'Incident', 'Returning'],
  InTransit: ['AtDelivery', 'Incident', 'Returning'],
  AtDelivery: ['Delivered', 'Incident', 'Returning'],
  Returning: ['Returned', 'Incident'],
};
const orderSections = [
  ['order-info', 'Servicio y precio'],
  ['order-actions', 'Acciones operativas'],
  ['order-history', 'Historial'],
  ['order-quotes', 'Cotizaciones'],
  ['order-custody', 'Custodia'],
  ['order-tracking', 'Seguimiento'],
  ['order-legal', 'Expediente legal'],
  ['order-incidents', 'Incidencias'],
  ['order-measurements', 'Mediciones'],
] as const;
const orderStages: { label: string; states: Status[] }[] = [
  { label: 'Solicitud', states: ['Requested'] },
  { label: 'Cotización', states: ['Quoted', 'PendingConfirmation', 'Scheduled'] },
  { label: 'Confirmado', states: ['Confirmed'] },
  { label: 'Recolección', states: ['ToPickup', 'AtPickup', 'Collected'] },
  { label: 'En tránsito', states: ['InTransit', 'AtDelivery'] },
  { label: 'Entregado', states: ['Delivered'] },
];

function OrderDetail({
  id,
  onBack,
  revision,
  refresh,
  canOperate,
  isAdmin,
}: PageProps & { id: string; onBack: () => void }) {
  const { data: d, error, loading } = useData<Detail>(`/orders/${id}`, revision);
  const tariffs = useData<Tariff[]>('/tariffs', revision);
  const couriers = useData<Courier[]>('/couriers', revision);
  const [editing, setEditing] = useState(false);
  if (!d)
    return (
      <div id="order-surface" tabIndex={-1}>
        <button onClick={onBack}>← Volver a pedidos</button>
        <ErrorBox message={error} />
        {loading && <Loading />}
      </div>
    );
  const o = d.order;
  const quote = d.quotes.find((q) => q.id === (o.acceptedQuoteId ?? o.currentQuoteId));
  const stage = orderStages.findIndex(({ states }) => states.includes(o.status));
  const reached = stage >= 0 ? stage : orderStages.reduce(
    (last, { states }, index) =>
      d.history.some(({ from, to }) => states.includes(from) || states.includes(to)) ? index : last,
    -1,
  );
  const activeTariffs = tariffs.data?.filter((t) => t.isActive) ?? [];
  const terminal = ['Delivered', 'Returned', 'Cancelled'].includes(o.status);
  const sections = orderSections.filter(([target]) => target !== 'order-actions' || (canOperate && !terminal));
  const incidentFrom = [...d.history].reverse().find((h) => h.to === 'Incident')?.from;
  const incidentCustody =
    incidentFrom && ['Collected', 'InTransit', 'AtDelivery', 'Returning'].includes(incidentFrom);
  const next =
    o.status === 'Incident'
      ? [
          ...new Set<Status>([
            ...(incidentFrom ? [incidentFrom] : []),
            incidentCustody ? 'Returning' : 'Cancelled',
          ]),
        ]
      : (nextStates[o.status] ?? []);
  return (
    <div id="order-surface" tabIndex={-1}>
      <div className="section-toolbar">
        <button onClick={onBack}>
          <span aria-hidden="true">←</span> Volver a pedidos
        </button>
      </div>
      <section className="order-heading panel" aria-labelledby="order-detail-title">
        <div className="panel-heading">
          <div className="record-badges">
            <h2 className="mono" id="order-detail-title">{o.reference}</h2>
            <Badge status={o.status} />
            <ModeBadge mode={o.mode} />
          </div>
          {o.acceptedTotal !== null && <span className="badge tone-positive">Aceptado: {money(o.acceptedTotal)}</span>}
        </div>
        <small>Versión {o.version} · Recibido {date(o.createdAt)}</small>
        <dl className="order-parties">
          <div><dt>Cliente</dt><dd>{o.customerName ?? '—'}</dd></div>
          <div><dt>Destinatario</dt><dd>{o.recipientName}</dd></div>
          <div><dt>Repartidor</dt><dd>{o.courierName ?? 'Sin asignar'}</dd></div>
        </dl>
        <ol className="order-stages" aria-label="Etapas del servicio">
          {orderStages.map(({ label }, index) => {
            const current = stage === index && o.status !== 'Delivered';
            const passed =
              index < reached || (stage === -1 && index === reached) || (stage === index && o.status === 'Delivered');
            return (
              <li key={label} aria-current={current ? 'step' : undefined} className={passed ? 'passed' : undefined}>
                <span aria-hidden="true">{passed ? '✓' : index + 1}</span> {label}
              </li>
            );
          })}
        </ol>
      </section>
      <nav className="order-jump" aria-label="Secciones del pedido">
        {sections.map(([target, label]) => (
          <button
            key={target}
            className="text-button"
            onClick={() => {
              const section = document.getElementById(target);
              section?.focus({ preventScroll: true });
              section?.scrollIntoView({ block: 'start' });
            }}
          >
            {label}
          </button>
        ))}
      </nav>
      <ErrorBox message={error} />
      <div className="detail-grid order-section" id="order-info" tabIndex={-1}>
        <section className="panel">
          <div className="panel-heading">
            <h2>Información del servicio</h2>
            {canOperate && o.status === 'Requested' && (
              <button onClick={() => setEditing(true)}>Editar</button>
            )}
          </div>
          <dl>
            <dt>Cliente</dt>
            <dd>{o.customerName}</dd>
            <dt>Destinatario</dt>
            <dd>
              {o.recipientName} · {o.recipientPhone}
            </dd>
            <dt>Recolección</dt>
            <dd>{o.pickupAddress}</dd>
            <dt>Entrega</dt>
            <dd>{o.deliveryAddress}</dd>
            <dt>Mercancía</dt>
            <dd>
              {o.cargo.description} · {o.cargo.weightKg} kg · {money(o.cargo.declaredValue)} declarados
            </dd>
            <dt>Dimensiones</dt>
            <dd>
              {o.cargo.lengthCm} × {o.cargo.widthCm} × {o.cargo.heightCm} cm
            </dd>
            <dt>Estado exterior / precinto</dt>
            <dd>
              {o.cargo.exteriorCondition} / {o.cargo.seal ?? 'Sin precinto'}
            </dd>
            <dt>Repartidor</dt>
            <dd>{o.courierName ?? 'Sin asignar'}</dd>
            <dt>Inicio previsto</dt>
            <dd>{date(o.serviceAt)}</dd>
            <dt>Reserva hasta</dt>
            <dd>{date(o.reservationEnd)}</dd>
          </dl>
        </section>
        <section className="panel">
          <h2>Precio y compromiso</h2>
          <div className="total-price">
            {money(o.acceptedTotal ?? quote?.total)}
            <span>{o.acceptedQuoteId ? 'Precio aceptado' : 'Cotización sin aceptar'}</span>
          </div>
          {quote && (
            <>
              <dl>
                <dt>Versión de tarifa</dt>
                <dd>{quote.tariffName ?? quote.tariffVersionId}</dd>
                <dt>Precio fijado al cotizar</dt>
                <dd>{date(quote.createdAt)}</dd>
                <dt>Validez de la cotización</dt>
                <dd>{date(quote.expiresAt)}</dd>
                {o.acceptedQuoteId && (
                  <>
                    <dt>Precio aceptado y fijado</dt>
                    <dd>{date(o.confirmedAt)}</dd>
                  </>
                )}
              </dl>
              <PriceBreakdown price={quote.price} />
              <p className="fine">
                {o.acceptedQuoteId
                  ? 'El precio aceptado conserva el desglose y las condiciones fijados al confirmar; no se agregan cobros posteriores.'
                  : 'El desglose corresponde a la cotización guardada y no se recalcula al cambiar el tarifario.'}
              </p>
              <p className="fine">
                Distancias, tiempos y minutos de navegación fueron ingresados y verificados por el operador; no
                hay proveedor de navegación conectado.
              </p>
            </>
          )}
          <div className="divider" />
          <dl>
            <dt>ETA original</dt>
            <dd>{date(o.originalEta)}</dd>
            <dt>ETA actualizado</dt>
            <dd>{date(o.updatedEta)}</dd>
            <dt>Ventana de recolección</dt>
            <dd>
              {date(o.pickupWindowStart)} — {date(o.pickupWindowEnd)}
            </dd>
            <dt>Ventana de entrega</dt>
            <dd>
              {date(o.deliveryWindowStart)} — {date(o.deliveryWindowEnd)}
            </dd>
          </dl>
          {o.acceptedBy && (
            <p className="fine">
              Aceptación registrada a nombre de {o.acceptedBy}. Borrador operativo; pendiente de validación
              jurídica.
            </p>
          )}
        </section>
      </div>
      {canOperate && !terminal && (
        <div className="detail-grid order-section" id="order-actions" tabIndex={-1}>
          {!o.acceptedQuoteId && (
            <section className="panel">
              <h2>{quote ? 'Nueva cotización' : 'Cotizar solicitud'}</h2>
              <p className="fine">
                Introduce distancias y tiempo consultados por el operador. No hay navegación automática
                conectada.
              </p>
              <ErrorBox message={tariffs.error} />
              <p className="fine">
                Solo se muestran tarifas publicadas y vigentes. Las cotizaciones guardadas conservan la versión
                y los montos con los que fueron emitidas.
              </p>
              {tariffs.loading && !tariffs.data ? (
                <Loading />
              ) : activeTariffs.length ? (
                <Form
                  key={`quote-${o.version}`}
                  label="Calcular y guardar cotización"
                  onDone={refresh}
                  onSubmit={(f, key) =>
                    api(
                      `/orders/${id}/quotes`,
                      {
                        version: o.version,
                        tariffVersionId: val(f, 'tariffVersionId'),
                        inputs: {
                          deliveryKm: num(f, 'deliveryKm'),
                          pickupKm: num(f, 'pickupKm'),
                          waitMinutes: num(f, 'waitMinutes'),
                          returnKm: num(f, 'returnKm'),
                          interdepartmental: check(f, 'interdepartmental'),
                          holiday: check(f, 'holiday'),
                          serviceAt: utc(val(f, 'serviceAt')),
                          navigationMinutes: num(f, 'navigationMinutes'),
                        },
                      },
                      'POST',
                      key,
                    )
                  }
                >
                  <Field label="Tarifa publicada y vigente">
                    <select name="tariffVersionId" required>
                      {activeTariffs.map((t) => (
                        <option key={t.id} value={t.id}>
                          {t.name}
                          {t.publication ? ` · vigente desde ${date(t.publication.effectiveFrom)}` : ''}
                        </option>
                      ))}
                    </select>
                  </Field>
                  <div className="form-grid">
                    {[
                      ['deliveryKm', 'Km de entrega'],
                      ['pickupKm', 'Km hasta recolección'],
                      ['waitMinutes', 'Espera prevista (min)'],
                      ['returnKm', 'Km de retorno imputable'],
                      ['navigationMinutes', 'Navegación hasta entrega (min)'],
                    ].map(([name, label]) => (
                      <Field key={name} label={label}>
                        <input
                          name={name}
                          type="number"
                          min={name === 'navigationMinutes' ? 1 : 0}
                          step={name.includes('Minutes') ? 1 : 0.01}
                          required
                          defaultValue={
                            quote?.inputs[name as 'deliveryKm'] ??
                            (name === 'waitMinutes' || name === 'returnKm' ? 0 : undefined)
                          }
                        />
                      </Field>
                    ))}
                    <Field label="Inicio previsto · El Salvador">
                      <input
                        name="serviceAt"
                        type="datetime-local"
                        required
                        defaultValue={localInput(new Date(Date.now() + 15 * 60000).toISOString())}
                      />
                    </Field>
                  </div>
                  <Check name="interdepartmental" label="Viaje interdepartamental" />
                  <Check name="holiday" label="Día festivo" />
                </Form>
              ) : (
                <div className="alert error" role="alert">
                  No hay una tarifa publicada y vigente. Un administrador debe publicar una versión antes de
                  cotizar.
                </div>
              )}
            </section>
          )}
          <section className="panel">
            <h2>Acciones operativas</h2>
            {next.length > 0 && (
              <Form
                key={`state-${o.version}`}
                label="Registrar cambio de estado"
                onDone={refresh}
                onSubmit={(f, key) =>
                  api(
                    `/orders/${id}/transition`,
                    {
                      version: o.version,
                      status: val(f, 'status'),
                      note: val(f, 'note'),
                      lostRequest: check(f, 'lostRequest'),
                    },
                    'POST',
                    key,
                  )
                }
              >
                <Field label="Siguiente estado">
                  <select name="status">
                    {next.map((s) => (
                      <option key={s} value={s}>
                        {statuses[s]}
                      </option>
                    ))}
                  </select>
                </Field>
                <Field label="Motivo o constancia">
                  <textarea
                    name="note"
                    maxLength={1000}
                    required
                    placeholder="Describe lo ocurrido y la constancia recibida…"
                  />
                </Field>
                <Check
                  name="lostRequest"
                  label="Si cancela: solicitud perdida por disponibilidad o rechazo de cotización"
                />
              </Form>
            )}
            {quote && ['PendingConfirmation', 'Scheduled'].includes(o.status) && (
              <>
                <div className="divider" />
                <h3>Confirmación y asignación manual</h3>
                <ErrorBox message={couriers.error} />
                <Form
                  key={`confirm-${o.version}`}
                  label="Confirmar y reservar capacidad"
                  onDone={refresh}
                  onSubmit={(f, key) =>
                    api(
                      `/orders/${id}/confirm`,
                      {
                        version: o.version,
                        quoteId: quote.id,
                        courierId: val(f, 'courierId'),
                        reservationEnd: utc(val(f, 'reservationEnd')),
                        availabilityConfirmed: check(f, 'availabilityConfirmed'),
                        coverageConfirmed: check(f, 'coverageConfirmed'),
                        routeCompatible: check(f, 'routeCompatible'),
                        acceptedBy: val(f, 'acceptedBy'),
                      },
                      'POST',
                      key,
                    )
                  }
                >
                  <Field label="Repartidor">
                    <select name="courierId" required>
                      <option value="">Seleccionar…</option>
                      {couriers.data?.map((c) => (
                        <option key={c.id} value={c.id}>
                          {c.name} · {c.status}
                        </option>
                      ))}
                    </select>
                  </Field>
                  <Field label="Reservar capacidad hasta · El Salvador">
                    <input name="reservationEnd" type="datetime-local" required />
                  </Field>
                  <Field label="Persona que acepta precio y condiciones">
                    <input name="acceptedBy" required maxLength={160} />
                  </Field>
                  <Check
                    name="availabilityConfirmed"
                    label="Disponibilidad verificada explícitamente"
                    required={o.mode === 'Emergency'}
                  />
                  <Check
                    name="coverageConfirmed"
                    label="Cobertura condicionada autorizada manualmente"
                    required={quote.manualCoverageRequired}
                  />
                  <Check
                    name="routeCompatible"
                    label="Ubicación, carga, seguridad, rentabilidad y compromisos revisados; ruta compatible"
                    required
                  />
                  <p className="fine">
                    Registro interno de aceptación. No constituye una firma electrónica validada. Las ventanas
                    Estándar y Express se cuentan desde la confirmación.
                  </p>
                </Form>
              </>
            )}
            {o.acceptedQuoteId &&
              ['Confirmed', 'ToPickup', 'AtPickup', 'Incident'].includes(o.status) &&
              !['Collected', 'InTransit', 'AtDelivery', 'Returning'].includes(
                o.status === 'Incident' ? (o.beforeIncident ?? '') : o.status,
              ) && (
                <>
                  <div className="divider" />
                  <details>
                    <summary>Reasignar o ampliar reserva</summary>
                    <p className="fine">
                      Se verifica de nuevo disponibilidad, vehículo, capacidad acumulada, exclusividad y
                      horario. La reasignación con mercancía bajo custodia requiere un procedimiento de
                      transferencia que todavía no está habilitado.
                    </p>
                    <Form
                      key={`reservation-${o.version}`}
                      label="Guardar reasignación o ampliación"
                      onDone={refresh}
                      onSubmit={(f, key) =>
                        api(
                          `/orders/${id}/reservation`,
                          {
                            version: o.version,
                            courierId: val(f, 'courierId'),
                            reservationEnd: utc(val(f, 'reservationEnd')),
                            reason: val(f, 'reason'),
                            routeReviewed: check(f, 'routeReviewed'),
                          },
                          'POST',
                          key,
                        )
                      }
                    >
                      <Field label="Repartidor asignado">
                        <select name="courierId" required defaultValue={o.courierId ?? ''}>
                          {couriers.data?.map((c) => (
                            <option key={c.id} value={c.id}>
                              {c.name} · {c.status}
                            </option>
                          ))}
                        </select>
                      </Field>
                      <Field label="Nueva reserva hasta · El Salvador">
                        <input
                          name="reservationEnd"
                          type="datetime-local"
                          required
                          defaultValue={localInput(o.reservationEnd ?? undefined)}
                        />
                      </Field>
                      <Field label="Motivo de cambio">
                        <input name="reason" required maxLength={1000} />
                      </Field>
                      <Check
                        name="routeReviewed"
                        label="Volví a revisar ubicación, ruta, compromisos y compatibilidad"
                        required
                      />
                    </Form>
                  </details>
                </>
              )}
            {o.acceptedQuoteId && (
              <>
                <div className="divider" />
                <h3>Actualizar ETA</h3>
                <Form
                  key={`eta-${o.version}`}
                  label="Actualizar estimación"
                  onDone={refresh}
                  onSubmit={(f, key) =>
                    api(
                      `/orders/${id}/eta`,
                      { version: o.version, eta: utc(val(f, 'eta')), reason: val(f, 'reason') },
                      'POST',
                      key,
                    )
                  }
                >
                  <Field label="Nuevo ETA · El Salvador">
                    <input name="eta" type="datetime-local" required />
                  </Field>
                  <Field label="Motivo">
                    <input name="reason" required maxLength={1000} />
                  </Field>
                  <p className="fine">La ventana contractual y el ETA original se conservan.</p>
                </Form>
              </>
            )}
          </section>
        </div>
      )}
      <section className="panel order-section" id="order-history" tabIndex={-1}>
        <h2>Historial del pedido</h2>
        <ol className="timeline">
          {d.history.map((h) => (
            <li key={h.id}>
              <span className="timeline-dot" />
              <div>
                <strong>{statuses[h.to]}</strong>
                <p>{h.note}</p>
                <small>
                  {date(h.createdAt)} · {h.actor}
                </small>
              </div>
            </li>
          ))}
        </ol>
      </section>
      <section className="panel order-section" id="order-quotes" tabIndex={-1}>
        <h2>Expediente de cotizaciones</h2>
        {d.quotes.length ? (
          d.quotes.map((q) => (
            <details key={q.id}>
              <summary>
                {money(q.total)} · {q.tariffName ?? q.tariffVersionId} · cotizada {date(q.createdAt)} · válida
                hasta {date(q.expiresAt)}
                {q.id === o.acceptedQuoteId ? ' · Aceptada' : ''}
              </summary>
              <div className="quote-history">
                <PriceBreakdown price={q.price} />
                <p className="fine">
                  Precio fijado al emitir la cotización el {date(q.createdAt)}. Distancias y tiempos fueron
                  ingresados y verificados por el operador; no hay proveedor de navegación conectado.
                </p>
                <pre>{JSON.stringify(q.conditions, null, 2)}</pre>
              </div>
            </details>
          ))
        ) : (
          <Empty>Sin cotizaciones registradas.</Empty>
        )}
      </section>
      <div className="order-section" id="order-custody" tabIndex={-1}>
        <Custody order={o} revision={revision} refresh={refresh} canOperate={canOperate} />
      </div>
      <div className="order-section" id="order-tracking" tabIndex={-1}>
        <OrderTracking order={o} revision={revision} refresh={refresh} canOperate={canOperate} />
      </div>
      <div className="order-section" id="order-legal" tabIndex={-1}>
        <OrderLegal order={o} revision={revision} refresh={refresh} canOperate={canOperate} />
      </div>
      <div className="order-section" id="order-incidents" tabIndex={-1}>
        <Incidents order={o} revision={revision} refresh={refresh} canOperate={canOperate} isAdmin={isAdmin} />
      </div>
      <div className="order-section" id="order-measurements" tabIndex={-1}>
        <OrderMeasurements order={o} revision={revision} refresh={refresh} canOperate={canOperate} />
      </div>
      {editing && (
        <Modal title="Editar solicitud" onClose={() => setEditing(false)}>
          <OrderForm
            refresh={refresh}
            order={o}
            revision={revision}
            onDone={() => {
              setEditing(false);
              refresh();
            }}
          />
        </Modal>
      )}
    </div>
  );
}
