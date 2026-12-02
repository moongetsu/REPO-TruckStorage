<h1 align="center">
  <img src="https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/thunderstore/icon.png?v=2" width="96" alt="TruckStorage"/>
  <br />
  R.E.P.O. TruckStorage
</h1>
<p align="center">
  <b>Keep leftover valuables and orbs in your truck between levels in <span style="color:#f0a500;">R.E.P.O.</span></b><br>
  <i>Save your extra loot for the next map, just like in Lethal Company.</i>
</p>

<hr>

## 📦 About

**TruckStorage** is a simple BepInEx mod for **R.E.P.O.** (v0.5.4+) that lets you keep extra valuables and enemy orbs inside the truck after you finish a level. When you leave the shop and load into the next map, your items will still be sitting in the truck waiting for you.

---

## 📸 Screenshots

| Stored Orbs (`$9,100` live readout) | Angled View |
| :---: | :---: |
| ![Stored Orbs Front](https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/assets/screenshots/tray-orbs-front.jpg) | ![Stored Orbs Top](https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/assets/screenshots/tray-orbs-top.jpg) |

| Truck Placement | Rusty Texture Close-up |
| :---: | :---: |
| ![Truck Placement](https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/assets/screenshots/tray-empty-truck.jpg) | ![Close-up](https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/assets/screenshots/tray-empty-closeup.jpg) |

<details>
<summary>Blender 3D Model</summary>

![Blender Model](https://raw.githubusercontent.com/moongetsu/REPO-TruckStorage/main/assets/screenshots/blender-model.jpg)

</details>

---

## 🚀 Features

- **Keep Loot Between Levels:** Leftover valuables and enemy orbs in the truck are saved when you leave a level and placed back in the truck on the next map with the same value
- **3D Storage Tray:** Adds a rusty metal tray in the truck with yellow and black stripes, side rails, and two work lights. Everything is packed inside `TruckStorage.dll`
- **Live Money Display:** Shows the total `$` value of the items currently on the tray, using the same font and style as the game's extraction screen
- **No Breaking in the Tray:** Items sitting inside the tray won't break or lose value when you drop them in (you can turn this off in the config)
- **Solid Side Rails:** The base and 3 side rails are solid so orbs don't roll out or clip through
- **Works With Game Saves:** Stored items are saved per save file (`truck_storage.json`), so you won't lose them if you close the game and come back later
- **Host-Only Multiplayer:** Only the host needs the mod for saving items, and everyone in the lobby sees the right item values
- **Lots of Config Options:** 36 settings you can tweak in the config file or in-game with `REPOConfig`

---

## ⚙️ How It Works

1. Put any extra valuables or orbs on the storage tray inside the truck
2. Finish the level and go to the shop like normal
3. When the next level loads, your items will spawn right back on the tray
4. Take them to an extraction point whenever you want to sell them

---

## 🛠️ Requirements

- **R.E.P.O.** (`v0.5.4+`)
- **BepInExPack** (`5.4.2100+`)
- *(Optional)* **REPOConfig** if you want to change settings in-game

<sub>*No extra asset files needed. The 3D model is built right into `TruckStorage.dll`.*</sub>

---

## 📦 Installation

### Thunderstore / r2modman
1. Install **TruckStorage** with Thunderstore Mod Manager or r2modman
2. Start R.E.P.O. modded

### Manual
1. Put `TruckStorage.dll` inside `BepInEx/plugins/TruckStorage/`
2. Start R.E.P.O.

---

## 🔧 Building from Source

No local game files needed. Just run:

```bash
dotnet build -c Release
```

---

## 📄 License

This mod uses the **MIT License**. Check [LICENSE](LICENSE) for details.
