import { homeFor } from './store.js';

// The public menu follows the club's existing website. Pages that live there link to it; sign-in and joining are in this app.
const SITE = 'https://www.combssailingclub.co.uk';
const ext = (label, path) => ({ label, href: SITE + path, external: true });

export function siteMenu(user) {
  const account = user
    ? [{ label: 'My account', href: homeFor(user) }]
    : [{ label: 'Join the club / Register', href: '#/signup' }, { label: 'Login', href: '#/login' }];
  return [
    { label: 'Club', children: [
      ext('History', '/history/'), ext('Constitution', '/constitution/'),
      ext('Bye Laws', '/constitution#byelaws'), ext('Boat park rules', '/constitution#boatparkrules'),
      ext('General Purposes committee', '/general-purposes-gp-committee-members/'), ext('Sailing committee', '/sailing-committee/'),
      { label: 'Join the club', href: '#/signup' }
    ] },
    { label: 'Sailing', children: [
      ext('Learn to sail', '/learn-to-sail/'), ext('Sailing instructions', '/sailing-instructions/'),
      ext('Rules supplement 2015', '/rules-supplement-2015/'), ext('Duties', '/duties/'), ext('Results', '/results-2/')
    ] },
    { label: 'Paddling & Swimming', children: [
      ext('Paddling committee', '/paddling-committee/'), ext('Paddling and swimming FAQs', '/paddling-and-swimming-faqs/'),
      ext('Club paddleboards', '/club-paddleboards/')
    ] },
    { label: 'Calendar', children: [ext('Calendar', '/calendar-2/'), ext('Duty swaps', '/duty-swaps/')] },
    { label: 'Members', children: [...account, ext('News', '/posts/'), ext('Restricted content', '/guides-and-manuals/')] },
    { ...ext('Weather', '/weather-at-combs-sailing-club/') },
    { ...ext('Contact us', '/contact-us/') }
  ];
}

export const homeCards = [
  { title: 'Sailing', text: 'Information on sailing, training and racing at Combs.', ...ext('Read more', '/learn-to-sail/') },
  { title: 'Paddling & Swimming', text: 'Information on paddling and swimming at Combs.', ...ext('Read more', '/paddling-and-swimming-faqs/') },
  { title: 'Race results', text: 'Results for races at Combs.', ...ext('Read more', '/results-2/') }
];
