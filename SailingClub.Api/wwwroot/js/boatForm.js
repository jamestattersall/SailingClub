// The boat fields shared by the membership application's boat request and the My boats page (see the boat-fields
// component in index.html).
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

export const blankBoat = () => ({ name: '', sailNumber: '', boatClass: '', boatTypeId: '', insurerName: '', insurancePolicyNumber: '', insuranceExpiresOn: null });

// What the API takes (MyBoatInput).
export const boatBody = b => ({
  name: b.name, sailNumber: text(b.sailNumber), boatClass: text(b.boatClass), boatTypeId: Number(b.boatTypeId),
  insurerName: text(b.insurerName), insurancePolicyNumber: text(b.insurancePolicyNumber), insuranceExpiresOn: b.insuranceExpiresOn || null
});
