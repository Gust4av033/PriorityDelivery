export type Mode = 'Standard' | 'Express' | 'Urgent' | 'Emergency';
export type Status =
  | 'Requested'
  | 'Quoted'
  | 'PendingConfirmation'
  | 'Scheduled'
  | 'Confirmed'
  | 'ToPickup'
  | 'AtPickup'
  | 'Collected'
  | 'InTransit'
  | 'AtDelivery'
  | 'Delivered'
  | 'Incident'
  | 'Returning'
  | 'Returned'
  | 'Cancelled';
export interface Customer {
  id: string;
  version: number;
  name: string;
  phone: string;
  email: string | null;
  address: string;
  business: boolean;
  active: boolean;
}
export interface Courier {
  vehicleId?: string | null;
  id: string;
  version: number;
  name: string;
  phone: string;
  status: string;
  capacityKg: number;
  maxConcurrentOrders: number;
  restrictions: string;
}
export interface Slot {
  id: string;
  version: number;
  courierId: string;
  start: string;
  end: string;
  blocked: boolean;
  note: string;
  active: boolean;
  changeReason: string;
  recurrenceId: string | null;
}
export interface Zone {
  id: string;
  version: number;
  name: string;
  level: string;
  coordinates: number[][];
  modes: Mode[];
  startHour: number;
  endHour: number;
  restrictions: string;
  active: boolean;
}
export interface Cargo {
  description: string;
  size: string;
  weightKg: number;
  lengthCm: number;
  widthCm: number;
  heightCm: number;
  declaredValue: number;
  exteriorCondition: string;
  seal: string | null;
}
export interface Order {
  beforeIncident: Status | null;
  vehicleId?: string | null;
  id: string;
  reference: string;
  version: number;
  customerId: string;
  customerName: string | null;
  recipientName: string;
  recipientPhone: string;
  pickupAddress: string;
  deliveryAddress: string;
  pickupLat: number;
  pickupLng: number;
  deliveryLat: number;
  deliveryLng: number;
  mode: Mode;
  status: Status;
  cargo: Cargo;
  currentQuoteId: string | null;
  acceptedQuoteId: string | null;
  acceptedTotal: number | null;
  courierId: string | null;
  courierName: string | null;
  createdAt: string;
  serviceAt: string | null;
  confirmedAt: string | null;
  reservationEnd: string | null;
  originalEta: string | null;
  updatedEta: string | null;
  pickupWindowStart: string | null;
  pickupWindowEnd: string | null;
  deliveryWindowStart: string | null;
  deliveryWindowEnd: string | null;
  completedAt: string | null;
  acceptedBy: string | null;
  conditionsSnapshot: string | null;
}
export interface PriceInput {
  deliveryKm: number;
  pickupKm: number;
  waitMinutes: number;
  returnKm: number;
  interdepartmental: boolean;
  holiday: boolean;
  serviceAt: string;
  navigationMinutes: number;
}
export interface PriceLine {
  code: string;
  amount: number;
  concept?: string | null;
  quantity?: number | null;
  unit?: string | null;
  rate?: number | null;
  calculation?: string | null;
}
export interface PriceResult {
  currency?: string;
  lines: PriceLine[];
  subtotal: number;
  tax: number;
  total: number;
  taxRate?: number | null;
}
export interface Quote {
  id: string;
  tariffVersionId: string;
  tariffName?: string | null;
  createdAt: string;
  total: number;
  expiresAt: string;
  manualCoverageRequired: boolean;
  inputs: PriceInput;
  price: PriceResult;
  conditions: unknown;
}
export interface History {
  id: string;
  from: Status;
  to: Status;
  actor: string;
  note: string;
  createdAt: string;
}
export interface Detail {
  order: Order;
  quotes: Quote[];
  history: History[];
}
export interface TariffRules {
  modes: Record<Mode, { base: number; perKm: number }>;
  includedKm: number;
  pickupIncludedKm: number;
  pickupPerKm: number;
  freeWaitMinutes: number;
  waitPerMinute: number;
  mediumFee: number;
  largeFee: number;
  returnPerKm: number;
  returnThresholdKm: number;
  holidayFee: number;
  nightFee: number;
  taxRate: number;
  dayEtaMarginMinutes: number;
  nightEtaMarginMinutes: number;
  maxDeclaredValue: number;
  maxAccumulatedValue: number;
  maxWeightKg: number;
  maxLengthCm: number;
  maxWidthCm: number;
  maxHeightCm: number;
  quoteValidityMinutes: number;
  stopMinutes: number;
  prolongedStopMinutes: number;
  deviationMeters: number;
  approachMeters: number;
  locationLossMinutes: number;
  maxGpsAccuracyMeters: number;
  stationaryRadiusMeters: number;
  movementSpeedMetersPerSecond: number;
  sustainedDeviationSeconds: number;
  maxGpsGapSeconds: number;
}
export type TariffRuleKey = Exclude<keyof TariffRules, 'modes'>;
export interface TariffPublication {
  id: string;
  publishedBy: string;
  effectiveFrom: string;
  reason: string;
  reviewReference: string | null;
  approvalReference: string | null;
  createdAt: string;
}
export interface Tariff {
  id: string;
  version: number;
  name: string;
  createdAt: string;
  createdBy: string;
  reason: string;
  status: 'Draft' | 'Scheduled' | 'Active' | 'Superseded' | string;
  isActive: boolean;
  rules: TariffRules;
  publication: TariffPublication | null;
}
export interface Ledger {
  reversesEntryId: string | null;
  reversed: boolean;
  signedAmount: number;
  id: string;
  orderId: string | null;
  kind: string;
  amount: number;
  description: string;
  occurredAt: string;
}
export interface Dashboard {
  income: number;
  costs: number;
  refunds: number;
  margin: number;
  totalOrders: number;
  activeOrders: number;
  lostRequests: number;
  incidents: number;
  delivered: number;
  onTime: number;
  availableCouriers: number;
  demandByHour: { hour: number; count: number }[];
  recentOrders: Order[];
}
export interface User {
  id: string;
  email: string;
  roles: string[];
  twoFactorEnabled: boolean;
}
export interface InternalUser {
  id: string;
  email: string;
  role: string;
  active: boolean;
  temporarilyLockedUntil: string | null;
  concurrencyStamp: string;
}
export const modes: Record<Mode, string> = {
  Standard: 'Estándar',
  Express: 'Express',
  Urgent: 'Urgente directo',
  Emergency: 'Emergencia 24/7',
};
export const statuses: Record<Status, string> = {
  Requested: 'Solicitado',
  Quoted: 'Cotizado',
  PendingConfirmation: 'Pendiente de confirmación',
  Scheduled: 'Programado',
  Confirmed: 'Confirmado',
  ToPickup: 'En camino a recolección',
  AtPickup: 'En punto de recolección',
  Collected: 'Recolectado',
  InTransit: 'En tránsito',
  AtDelivery: 'En punto de entrega',
  Delivered: 'Entregado',
  Incident: 'Incidencia',
  Returning: 'En devolución',
  Returned: 'Devuelto',
  Cancelled: 'Cancelado',
};
export const courierStatuses: Record<string, string> = {
  Available: 'Disponible',
  AvailableOnRoute: 'Disponible en ruta',
  Busy: 'Ocupado',
  Exclusive: 'Servicio exclusivo',
  OffDuty: 'Fuera de servicio',
};
