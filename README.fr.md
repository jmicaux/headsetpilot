# HeadsetPilot

[English](README.md)

> **Projet non officiel.** HeadsetPilot n'a aucun lien avec Bose Corporation, qui ne l'a ni approuvé ni ne le prend en charge. Bose et QuietComfort sont des marques de leur propriétaire. L'application repose sur un protocole issu de rétro-ingénierie : utilisation à tes risques.

Application Windows pour piloter des casques et écouteurs Bluetooth, avec prise en charge de Bose : connecter, déconnecter, basculer le son et régler l’appareil. Sans compte ni cloud.

![version](https://img.shields.io/badge/version-0.1.1-blue) ![platform](https://img.shields.io/badge/platform-Windows_10_/_11-3b82f6) ![stack](https://img.shields.io/badge/stack-.NET_10_WinForms-8b5cf6) ![packages](https://img.shields.io/badge/third--party_packages-none-brightgreen)

**Aperçu : [jmicaux.github.io/headsetpilot](https://jmicaux.github.io/headsetpilot/)**

![HeadsetPilot, onglet Casque en anglais, avec des données de démonstration](assets/screenshot.png)

Si l'application te plaît, tu peux la soutenir :

[![Buy Me A Coffee](https://img.shields.io/badge/Buy_me_a_coffee-ffdd00?style=flat-square&logo=buymeacoffee&logoColor=1a1a1a)](https://buymeacoffee.com/jmicaux)

## Pourquoi cette application

Sur iPhone, l'application Bose permet de connecter, déconnecter et basculer son casque d'un appareil à l'autre. Je n'ai pas trouvé d'application Bose officielle pour Windows qui le fasse (recherche de décembre 2026 ; s'il en existe une, ouvre un ticket).

HeadsetPilot comble ce manque : connecter ou déconnecter le PC, envoyer le son vers un autre appareil mémorisé par le casque, et régler le casque, sans compte ni cloud. Elle rappelle aussi le casque après une coupure, ce qui est particulièrement utile quand on change de pièce puis qu'on revient : la reconnexion automatique de Windows gère mal ce cas (le gain de temps reste à mesurer).

Seuls les casques et écouteurs Bose sont concernés : les autres marques ne parlent pas le même protocole.

Interface en français ou en anglais : elle suit la langue de Windows, et se change dans l'onglet Options.

Tout se passe en local, en Bluetooth : pas de compte, pas de cloud, aucune donnée envoyée.

Version 0.1, préliminaire. La connexion et la lecture des informations ont été essayées sur du matériel réel, mais pas toutes les fonctions : le tableau ci-dessous décrit ce que l'application sait demander, pas ce qui a été vérifié sur chaque modèle.

## Ce que fait l'application

| Fonction | QC35 / QC35 II | Autres modèles |
|---|---|---|
| Modèle exact, firmware, batterie | oui | oui (batterie gauche, droite et boîtier pour les écouteurs) |
| Réduction de bruit | Désactivée, Faible, Élevée | curseur 0 à 10 et/ou modes Quiet / Aware selon le modèle |
| Arrêt automatique | Jamais, 5, 20, 40, 60 min, 3 h | si le casque le gère |
| Nom du casque, annonces vocales et langue | oui | oui |
| Liste des appareils mémorisés, bascule de l'audio | oui | si le casque le gère |
| Égaliseur 3 bandes, interrupteur multipoint | non (le QC35 n'en a pas) | si le casque le gère |
| Reconnexion automatique | oui | oui |

L'application interroge le casque en lecture au démarrage et n'affiche que les réglages qu'il accepte.

### Reconnexion automatique

Quand le casque sort de portée, Windows ne le rappelle que de temps en temps. HeadsetPilot le rappelle lui‑même toutes les 5 secondes pendant 15 minutes (les deux valeurs se règlent dans Options). Dès que le casque répond, l'application lui demande de rebrancher l'audio sur ce PC.

Si tu envoies volontairement l'audio vers un autre appareil (« Basculer l’audio vers » > un autre ordinateur qui n’est pas déjà connecté), la reconnexion automatique se met en veille. Elle reprend quand tu cliques sur « Récupérer le son sur ce PC ».

## Installation

**[Télécharger HeadsetPilot.exe](https://github.com/jmicaux/headsetpilot/releases/latest/download/HeadsetPilot.exe)** (dernière version, Windows 10/11, rien d’autre à installer). L’exe n’est pas signé : Windows peut afficher un avertissement ou le bloquer.

Tu peux aussi le compiler toi-même.

### Option A : compiler sur ton PC

1. Installer le SDK .NET 10 : `winget install Microsoft.DotNet.SDK.10`
2. Dans le dossier du projet :

```
dotnet publish HeadsetPilot.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

3. Lancer `publish\HeadsetPilot.exe`.

### Option B : laisser GitHub compiler

Pousse le dossier dans un dépôt GitHub. Le workflow `.github/workflows/build.yml` lance les tests puis produit `HeadsetPilot.exe`, à télécharger dans l'onglet Actions (artefact `HeadsetPilot-win-x64`).

L'exe n'est pas signé. Windows SmartScreen peut afficher un avertissement au premier lancement (« Informations complémentaires » puis « Exécuter quand même »). Si le Contrôle intelligent des applications est activé, Windows peut bloquer l'exe sans proposer de passer outre. Le désactiver réduit la protection de tout le PC : c'est une décision à prendre en connaissance de cause.

## Premier lancement

1. Le casque doit d'abord être appairé dans Paramètres > Bluetooth et appareils.
2. Ferme tout autre utilitaire qui pilote le casque sur ce PC : un seul programme peut tenir le canal de contrôle à la fois.
3. Choisis le casque dans la liste puis clique sur Connecter. L'onglet Casque affiche alors le modèle exact.
4. Si quelque chose ne marche pas : onglet Journal > « Lancer le diagnostic » > « Copier le journal », et joins le résultat à un ticket GitHub. Le diagnostic fait uniquement des lectures. La copie masque les adresses Bluetooth et les noms d'appareils connus ; relis quand même le texte avant de le publier.

Les réglages sont dans `%AppData%\HeadsetPilot\settings.json`.

## Limites connues

- Le premier appairage se fait toujours dans les paramètres Bluetooth de Windows.
- Les commandes viennent de la rétro‑ingénierie publiée par d'autres. Ces projets les ont vérifiées sur QC35 ; seule une partie l'a été avec HeadsetPilot.

## Origine du protocole

Le protocole BMAP a été documenté par des projets open source :

- bosectl (aaronsb, licence MIT) : https://github.com/aaronsb/bosectl
- based-connect (Denton-L) : https://github.com/Denton-L/based-connect
- SaorCon (platinum95), utilitaire Windows pour QC35 et NC700 : https://github.com/platinum95/SaorCon

## Qualité

Ce projet suit une démarche de revue documentée : accessibilité, sécurité, performances et qualité du code.

Voir [QUALITY.md](QUALITY.md) (en anglais).

## Licence

Sous licence [PolyForm Noncommercial 1.0.0](LICENSE.md) : tu peux copier, modifier et partager ce projet
**à des fins non commerciales**, en conservant l'attribution (`Required Notice: Copyright jmicaux`).
L'usage commercial n'est pas autorisé.

## Crédits

Application sans lien avec Bose Corporation, ni approuvée ni certifiée par elle. Bose, QuietComfort et SoundLink sont des
marques de leur propriétaire.

Développé par un heureux propriétaire d'un QC35, d'écouteurs Bose et d'une enceinte SoundLink.

Réalisé avec l'aide de [Claude](https://claude.ai/code).
