package phy.maps
{
   import flash.display.Bitmap;
   import flash.display.BitmapData;
   import flash.display.BlendMode;
   import flash.geom.Matrix;
   import flash.geom.Point;
   import flash.geom.Rectangle;
   import flash.utils.Dictionary;

   public class Tile extends Bitmap
   {

      // Crater shape -> the same shape with its alpha inverted (see invertedAlpha).
      private static var _erasers:Dictionary = new Dictionary();

      private var _digable:Boolean;

      public function Tile(param1:BitmapData, param2:Boolean)
      {
         super(param1);
         this._digable = param2;
      }

      // Digs a crater: the ground loses the crater shape's alpha (BlendMode.ERASE), then the crater brink is
      // drawn where the ground is still there.
      //
      // Done with copyPixels only. BitmapData.draw runs on the GPU in Ruffle, and the next CPU read of the
      // ground (the brink mask below, then the physics' getPixel32 on every frame) waits for the GPU and
      // copies the bitmap back: the game froze for ~150 ms per crater (several per shot with 3-shot weapons).
      // copyPixels runs on the CPU, where the ground then stays. Same pixels as the draw version (alpha within
      // a few levels at the soft edges). A scaled or rotated crater (not seen in the game) keeps the draws.
      public function Dig(param1:Point, param2:Bitmap, param3:Bitmap = null) : void
      {
         if(!this._digable)
         {
            return;
         }
         if(Boolean(param2) && !isPlain(param2) || Boolean(param3) && !isPlain(param3))
         {
            this.digWithDraw(param1,param2,param3);
            return;
         }
         var _loc4_:BitmapData = null;
         if(param2)
         {
            var _loc5_:BitmapData = param2.bitmapData;
            var _loc6_:int = Math.floor(param1.x - _loc5_.width / 2);
            var _loc7_:int = Math.floor(param1.y - _loc5_.height / 2);
            var _loc8_:Rectangle = new Rectangle(_loc6_,_loc7_,_loc5_.width,_loc5_.height).intersection(bitmapData.rect);
            if(_loc8_.width > 0 && _loc8_.height > 0)
            {
               // ERASE: ground alpha times (1 - crater alpha). copyPixels with an alpha source multiplies the
               // alphas; onto an empty bitmap that is the ground with the inverted crater alpha.
               _loc4_ = new BitmapData(_loc8_.width,_loc8_.height,true,0);
               _loc4_.copyPixels(bitmapData,_loc8_,new Point(0,0),invertedAlpha(_loc5_),new Point(_loc8_.x - _loc6_,_loc8_.y - _loc7_),true);
               bitmapData.copyPixels(_loc4_,_loc4_.rect,_loc8_.topLeft);
               _loc4_.dispose();
            }
         }
         if(param3)
         {
            // Keep the crater brink only where the ground is still there (copyPixels with the ground as alpha
            // source; BlendMode.ALPHA draws are wrong in Ruffle), then draw it over the ground (NORMAL).
            var _loc9_:BitmapData = param3.bitmapData;
            var _loc10_:Point = new Point(Math.floor(param1.x - _loc9_.width / 2),Math.floor(param1.y - _loc9_.height / 2));
            _loc4_ = new BitmapData(_loc9_.width,_loc9_.height,true,0);
            _loc4_.copyPixels(_loc9_,_loc9_.rect,new Point(0,0),bitmapData,_loc10_,true);
            bitmapData.copyPixels(_loc4_,_loc4_.rect,_loc10_,null,null,true);
            _loc4_.dispose();
         }
      }

      private static function isPlain(param1:Bitmap) : Boolean
      {
         return param1.bitmapData != null && param1.scaleX == 1 && param1.scaleY == 1 && param1.rotation == 0 && param1.blendMode == BlendMode.NORMAL;
      }

      // The crater shape with its alpha inverted, made once per shape. A pixel loop: Ruffle's colorTransform
      // leaves fully transparent pixels at 0 instead of turning them opaque.
      private static function invertedAlpha(param1:BitmapData) : BitmapData
      {
         var _loc2_:BitmapData = _erasers[param1];
         if(_loc2_ == null)
         {
            _loc2_ = new BitmapData(param1.width,param1.height,true,0);
            for(var _loc3_:int = 0; _loc3_ < param1.height; _loc3_++)
            {
               for(var _loc4_:int = 0; _loc4_ < param1.width; _loc4_++)
               {
                  _loc2_.setPixel32(_loc4_,_loc3_,255 - (param1.getPixel32(_loc4_,_loc3_) >>> 24) << 24);
               }
            }
            _erasers[param1] = _loc2_;
         }
         return _loc2_;
      }

      // The previous version, for a scaled or rotated crater.
      private function digWithDraw(param1:Point, param2:Bitmap, param3:Bitmap) : void
      {
         var _loc4_:BitmapData = null;
         var _loc5_:Matrix = new Matrix(1,0,0,1,param1.x,param1.y);
         if(param2)
         {
            _loc5_.tx -= param2.width / 2;
            _loc5_.ty -= param2.height / 2;
            bitmapData.draw(param2,_loc5_,null,BlendMode.ERASE);
         }
         if(param3)
         {
            _loc4_ = new BitmapData(param3.bitmapData.width,param3.bitmapData.height,true,0);
            _loc4_.copyPixels(param3.bitmapData,param3.bitmapData.rect,new Point(0,0),bitmapData,new Point(param1.x - param3.width / 2,param1.y - param3.height / 2),true);
            _loc5_.tx = param1.x - param3.width / 2;
            _loc5_.ty = param1.y - param3.height / 2;
            bitmapData.draw(_loc4_,_loc5_,null,param3.blendMode);
            _loc4_.dispose();
         }
      }

      public function DigFillRect(param1:Rectangle) : void
      {
         bitmapData.fillRect(param1,0);
      }

      public function GetAlpha(param1:int, param2:int) : uint
      {
         return bitmapData.getPixel32(param1,param2) >> 24 & 0xFF;
      }

      public function dispose() : void
      {
         bitmapData.dispose();
      }
   }
}
