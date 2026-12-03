// allergens: what the option adds to the plate (an "Egg" extra adds Egg). available = false: sold out right now
export type Opt = { id: number; type: "Size" | "Extra" | "Swap"; name: string; delta: number; allergens: string[]; available: boolean };
// allergens: every allergen in the ingredient (soy sauce = Soy and Wheat). available = false: sold out right now
export type Ingredient = { id: number; name: string; allergens: string[]; removable: boolean; available: boolean };
export type Dish = {
  id: number; name: string; cat: string; price: number; description: string | null; allergens: string[];
  ingredients: Ingredient[]; options: Opt[]; available: boolean;
};
export const CATS = ["All", "Mains", "Sides", "Desserts", "Drinks"];
export const ALLERGENS = ["Peanuts", "Tree nuts", "Milk", "Egg", "Wheat", "Soy", "Fish", "Shrimp", "Shellfish", "Sesame"];

// Removable ingredients that are sold out: they are left out of the dish automatically
export const soldOutExtras = (d: Dish) => d.ingredients.filter((i) => i.removable && !i.available);
