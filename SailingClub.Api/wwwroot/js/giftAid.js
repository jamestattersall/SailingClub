// The Gift Aid declaration a donor ticks, shared by the join form and My details (Account), so both say the same thing.
export const giftAidDeclaration =
  'I am a UK taxpayer and I want Combs Sailing Club to treat this donation as a Gift Aid donation. I understand that if I pay ' +
  'less Income Tax and/or Capital Gains Tax in the current tax year than the amount of Gift Aid claimed on all my donations, ' +
  'it is my responsibility to pay any difference.';

// What Gift Aid adds: 25p for every £1 given (basic rate tax).
export const giftAidOn = amount => Math.round((Number(amount) || 0) * 25) / 100;
